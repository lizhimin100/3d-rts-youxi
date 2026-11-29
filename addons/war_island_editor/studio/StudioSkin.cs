#if TOOLS
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 数据工作台的皮肤（深岩 + 暗金）。
    /// 只在这里定义颜色/间距/字号，页面里不许再散落 StyleBoxOverride。
    /// </summary>
    public static class StudioSkin
    {
        public static readonly Color Bg = new Color("#0E1219");
        public static readonly Color Panel = new Color("#141A24");
        public static readonly Color Card = new Color("#1B2230");
        public static readonly Color CardDeep = new Color("#111722");
        public static readonly Color Stroke = new Color("#2B3548");
        public static readonly Color StrokeSoft = new Color("#1F2734");
        public static readonly Color Text = new Color("#E6EDF7");
        public static readonly Color Sub = new Color("#9AA8BC");
        public static readonly Color Dim = new Color("#6B7A90");
        public static readonly Color Gold = new Color("#F0B95A");
        public static readonly Color Cyan = new Color("#4EA1FF");
        public static readonly Color Green = new Color("#45D6A2");
        public static readonly Color Red = new Color("#FF5A52");
        public static readonly Color Violet = new Color("#B07CE0");
        public static readonly Color RowAlt = new Color("#101620");

        public const int FontBody = 13;
        public const int FontSmall = 11;
        public const int FontTitle = 16;
        public const int FontHuge = 19;

        public static StyleBoxFlat Box(Color bg, Color border, int radius = 8, int borderWidth = 1, float padH = 10f, float padV = 6f)
        {
            var sb = new StyleBoxFlat
            {
                BgColor = bg,
                CornerRadiusTopLeft = radius,
                CornerRadiusTopRight = radius,
                CornerRadiusBottomLeft = radius,
                CornerRadiusBottomRight = radius,
                ContentMarginLeft = padH,
                ContentMarginRight = padH,
                ContentMarginTop = padV,
                ContentMarginBottom = padV,
                BorderWidthLeft = borderWidth,
                BorderWidthRight = borderWidth,
                BorderWidthTop = borderWidth,
                BorderWidthBottom = borderWidth,
                BorderColor = border,
            };
            return sb;
        }

        /// <summary>整屏主题：一次编译，控件不再各自覆盖字色。</summary>
        public static Theme Build()
        {
            var theme = new Theme();
            theme.DefaultFontSize = FontBody;

            theme.SetColor("font_color", "Label", Text);
            theme.SetColor("font_color", "Button", Sub);
            theme.SetColor("font_hover_color", "Button", Text);
            theme.SetColor("font_pressed_color", "Button", Gold);
            theme.SetColor("font_color", "LineEdit", Text);
            theme.SetColor("font_placeholder_color", "LineEdit", Dim);
            theme.SetColor("font_color", "TextEdit", Text);
            theme.SetColor("font_color", "Tree", Text);
            theme.SetColor("font_color", "CheckBox", Text);

            theme.SetStylebox("panel", "PanelContainer", Box(Panel, StrokeSoft, 8, 1, 0f, 0f));
            theme.SetStylebox("panel", "Panel", Box(Card, StrokeSoft, 8, 1, 0f, 0f));

            theme.SetStylebox("normal", "Button", Box(Card, Stroke, 7, 1, 10f, 5f));
            theme.SetStylebox("hover", "Button", Box(CardDeep, Gold, 7, 1, 10f, 5f));
            theme.SetStylebox("pressed", "Button", Box(new Color("#2A2415"), Gold, 7, 1, 10f, 5f));
            theme.SetStylebox("disabled", "Button", Box(CardDeep, StrokeSoft, 7, 1, 10f, 5f));
            theme.SetStylebox("focus", "Button", new StyleBoxEmpty());

            theme.SetStylebox("normal", "LineEdit", Box(CardDeep, Stroke, 9, 1, 10f, 5f));
            theme.SetStylebox("focus", "LineEdit", Box(CardDeep, Cyan, 9, 1, 10f, 5f));

            theme.SetStylebox("normal", "TextEdit", Box(CardDeep, StrokeSoft, 6, 1, 6f, 4f));
            theme.SetStylebox("focus", "TextEdit", Box(CardDeep, Cyan, 6, 1, 6f, 4f));

            theme.SetStylebox("panel", "PopupPanel", Box(Card, Stroke, 8, 1, 0f, 0f));
            theme.SetStylebox("panel", "AcceptDialog", Box(Panel, Stroke, 10, 1, 12f, 10f));

            theme.SetStylebox("panel", "Tree", Box(CardDeep, StrokeSoft, 6, 1, 0f, 0f));
            theme.SetColor("font_color", "Tree", Text);
            theme.SetColor("font_selected_color", "Tree", Text);
            theme.SetColor("guide_color", "Tree", new Color(1, 1, 1, 0.06f));
            theme.SetColor("relationship_line_color", "Tree", Stroke);
            theme.SetConstant("v_separation", "Tree", 4);
            theme.SetConstant("h_separation", "Tree", 8);
            theme.SetFontSize("font_size", "Tree", FontBody);

            return theme;
        }

        public static Label Label(string text, int size = FontBody, Color? color = null)
        {
            var lbl = new Label { Text = text };
            lbl.AddThemeFontSizeOverride("font_size", size);
            lbl.AddThemeColorOverride("font_color", color ?? Text);
            return lbl;
        }

        public static Label Caption(string text, Color? color = null)
        {
            return Label(text, FontSmall, color ?? Dim);
        }

        public static Label Strong(string text, Color? color = null)
        {
            return Label(text, FontTitle, color ?? Text);
        }

        public static Button Button(string text, Color? accent = null, int height = 32)
        {
            var btn = new Button
            {
                Text = text,
                CustomMinimumSize = new Vector2(0, height),
                FocusMode = Control.FocusModeEnum.None,
            };
            Color a = accent ?? Sub;
            btn.AddThemeColorOverride("font_color", a);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            return btn;
        }

        public static Button PrimaryButton(string text, Color accent, int height = 34)
        {
            var btn = Button(text, accent, height);
            Color soft = new Color(accent.R, accent.G, accent.B, 0.16f);
            Color softer = new Color(accent.R, accent.G, accent.B, 0.30f);
            btn.AddThemeStyleboxOverride("normal", Box(soft, accent, 8, 1, 14f, 6f));
            btn.AddThemeStyleboxOverride("hover", Box(softer, accent, 8, 1, 14f, 6f));
            btn.AddThemeStyleboxOverride("pressed", Box(softer, accent, 8, 2, 14f, 6f));
            return btn;
        }

        public static PanelContainer PanelBox(Color bg, Color border, int radius = 8, float padH = 10f, float padV = 6f)
        {
            var pc = new PanelContainer();
            pc.AddThemeStyleboxOverride("panel", Box(bg, border, radius, 1, padH, padV));
            return pc;
        }

        public static ColorRect Separator(bool vertical = false)
        {
            var r = new ColorRect { Color = StrokeSoft };
            if (vertical) r.CustomMinimumSize = new Vector2(1, 0);
            else r.CustomMinimumSize = new Vector2(0, 1);
            return r;
        }

        public static Control Spacer()
        {
            return new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        }

        public static HBoxContainer HBox(int separation = 8)
        {
            var h = new HBoxContainer();
            h.AddThemeConstantOverride("separation", separation);
            return h;
        }

        public static VBoxContainer VBox(int separation = 8)
        {
            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", separation);
            return v;
        }

        /// <summary>把控件四边包进固定留白（Control 的锚点由调用方决定）。</summary>
        public static MarginContainer Margin(Control child, int left, int top, int right, int bottom)
        {
            var m = new MarginContainer();
            m.AddThemeConstantOverride("margin_left", left);
            m.AddThemeConstantOverride("margin_top", top);
            m.AddThemeConstantOverride("margin_right", right);
            m.AddThemeConstantOverride("margin_bottom", bottom);
            m.AddChild(child);
            return m;
        }
    }
}
#endif
