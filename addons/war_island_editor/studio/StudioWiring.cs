#if TOOLS
using System;
using System.Collections.Generic;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 参数化具名回调的**载体对象**（取代 GDScript 的 `callable.bind(...)`）。
    ///
    /// 为什么需要它：Godot 4.7 的 C# `Callable` 只有 `Callable.From(委托)` 与
    /// `Callable(GodotObject, StringName)` 两种构造，**没有 Bind**；而
    /// `Callable.From(() =&gt; ...)` 正是 `ManagedCallableMiddleman` / `delegate_handle.value is null`
    /// 的源头 —— 原生 Callable 只握委托的弱句柄，委托被 GC 掉、按钮还活着，一点就炸。
    ///
    /// 这里换成：原生 Callable 指向**本对象的具名方法 `Fire()`**，
    /// 参数（tabId / 行控件 / 变量名…）放在本对象的托管字段里，由 <see cref="StudioWires"/> 强引用持有。
    /// 生命周期与接线完全一致：断线时一起释放，绝不出现"委托先死、按钮还活"。
    /// </summary>
    internal sealed partial class StudioRelay : RefCounted
    {
        /// <summary>无参信号（pressed / text_changed / focus_entered…）。</summary>
        public Action Handler;
        public Action<bool> BoolHandler;
        public Action<long> LongHandler;
        public Action<double> DoubleHandler;
        public Action<string> TextHandler;
        public Action<InputEvent> InputHandler;

        /// <summary>信号调用的唯一入口：全部是**具名方法**、签名可封送，绝不指向委托。</summary>
        public void Fire()
        {
            Action handler = Handler;
            if (handler != null) handler();
        }

        public void FireBool(bool value)
        {
            Action<bool> handler = BoolHandler;
            if (handler != null) handler(value);
        }

        public void FireLong(long value)
        {
            Action<long> handler = LongHandler;
            if (handler != null) handler(value);
        }

        public void FireDouble(double value)
        {
            Action<double> handler = DoubleHandler;
            if (handler != null) handler(value);
        }

        public void FireText(string value)
        {
            Action<string> handler = TextHandler;
            if (handler != null) handler(value);
        }

        public void FireInput(InputEvent value)
        {
            Action<InputEvent> handler = InputHandler;
            if (handler != null) handler(value);
        }

        /// <summary>无参入口的方法名（源码生成器生成）。</summary>
        public static StringName Method => MethodName.Fire;
    }

    /// <summary>
    /// 工作台的**具名信号接线簿**——根治 `ManagedCallableMiddleman` / `delegate_handle.value is null`。
    ///
    /// 纪律（本文件 + 各 View 的 `MethodName.*` 绑定共同保证）：
    ///   · 原生 Callable 只允许两种形态：`new Callable(node, MethodName.Xxx)`（无参具名方法）
    ///     或 `new Callable(relay, StudioRelay.Method)`（参数化，参数在 relay 字段里）；
    ///   · **禁止** `btn.Pressed += 委托` / `Callable.From(闭包)` —— 那是弱句柄，编辑器程序集一重载就死；
    ///   · 每条接线登记在这里：重建控件前 `UnwireOwner`、退出场景树 `UnwireAll`，
    ///     保证「先断线 → 再 RemoveChild → 最后 QueueFree」，也顺带把 relay 的强引用一起放掉。
    /// </summary>
    internal sealed class StudioWires
    {
        private struct Entry
        {
            public GodotObject Owner;
            public StringName Signal;
            public Callable Call;
            /// <summary>参数化接线的载体；null = 直接指向 Owner 自己的具名方法。</summary>
            public RefCounted Relay;
        }

        private readonly List<Entry> _entries = new List<Entry>();

        /// <summary>已登记条数（自检探针读它）。</summary>
        public int Count => _entries.Count;

        /// <summary>接一条"无参具名方法"的线。</summary>
        public void Wire(GodotObject owner, StringName signal, Callable call)
        {
            Add(owner, signal, call, null);
        }

        /// <summary>接一条参数化线：原生 Callable 指向 relay 的具名方法（默认 `Fire()`），参数在 relay 字段里。</summary>
        public void Wire(GodotObject owner, StringName signal, StudioRelay relay, string relayMethod = "")
        {
            if (relay == null) return;
            StringName method = string.IsNullOrEmpty(relayMethod) ? StudioRelay.Method : relayMethod;
            Add(owner, signal, new Callable(relay, method), relay);
        }

        private void Add(GodotObject owner, StringName signal, Callable call, RefCounted relay)
        {
            if (owner == null || !GodotObject.IsInstanceValid(owner)) return;
            if (call.Target == null) return;
            if (owner.IsConnected(signal, call)) return;
            owner.Connect(signal, call, 0);
            _entries.Add(new Entry { Owner = owner, Signal = signal, Call = call, Relay = relay });
        }

        /// <summary>断开挂在某个控件上的全部线（重建一行 / 重建页签条之前必须调）。</summary>
        public void UnwireOwner(GodotObject owner)
        {
            if (owner == null) return;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry e = _entries[i];
                if (!ReferenceEquals(e.Owner, owner)) continue;
                Disconnect(e);
                _entries.RemoveAt(i);
            }
        }

        /// <summary>退出场景树时的总清理（`_ExitTree` 调；重复调用安全）。</summary>
        public void UnwireAll()
        {
            for (int i = _entries.Count - 1; i >= 0; i--) Disconnect(_entries[i]);
            _entries.Clear();
        }

        private static void Disconnect(Entry e)
        {
            try
            {
                if (e.Owner == null || !GodotObject.IsInstanceValid(e.Owner)) return;
                if (e.Owner.IsConnected(e.Signal, e.Call)) e.Owner.Disconnect(e.Signal, e.Call);
            }
            catch (Exception)
            {
                // 节点已在释放流程里：断不开也不算错，重点是**不要再把死委托留着**。
            }
        }
    }
}
#endif
