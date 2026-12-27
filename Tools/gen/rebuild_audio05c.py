"""05C 原创音源。仓库根目录运行，默认只审计，--render 才写回。渲染依赖与音源见 Content/audio/来源.md。"""
import csv
import json
import sys
import wave
from pathlib import Path
import numpy as np

RATE = 44100
TAU = 2 * np.pi
rng = np.random.default_rng(51227)
root = Path("Content/audio")
report = Path(".artifacts/05bc")
report.mkdir(exist_ok=True, parents=True)


def clock(seconds):
    return np.arange(round(seconds * RATE)) / RATE


def air(t, center, width):
    # 频域塑形摩擦声和气流，避免满带白噪声。
    f = np.fft.rfftfreq(t.size, 1 / RATE)
    shape = np.exp(-0.5 * ((f - center) / width) ** 2) * np.minimum(f / 90, 1)
    y = np.fft.irfft(np.fft.rfft(rng.normal(size=t.size)) * shape, n=t.size)
    return y / y.std()


def ring(t, hz, decay, attack=.004, fall=0):
    phase = hz * t + fall * .04 * (1 - np.exp(-t / .04))
    return np.sin(TAU * phase) * np.exp(-t / decay) * (1 - np.exp(-t / attack))


def store(path, y, db, loop=False):
    y -= y.mean(axis=0)
    if loop:
        # 在尾部渐进消除接缝处的直流跳变，保留小节长度。
        y[-512:] += np.linspace(0, 1, 512)[:, None]**2 * (y[0]-y[-1])
    else:
        n = min(1000, len(y) // 6)
        y.reshape(len(y),-1)[:90] *= np.linspace(0, 1, 90)[:,None]
        y.reshape(len(y),-1)[-n:] *= np.linspace(1, 0, n)[:,None]
    pcm = np.rint(y * (32767 * 10 ** (db / 20) / abs(y).max())).astype('<i2')
    with wave.open(str(path), 'wb') as w:
        w.setparams((y.ndim, 2, RATE, 0, 'NONE', ''))
        w.writeframes(pcm.tobytes())


# 仅从单音演奏项目原创曲谱。保留原始双声道，不叠振荡器、铺底或人工回声。
source = report / 'v2'
sys.path.insert(0, str(source / 'lib'))


def music():
    import soundfile as sf
    piano = {}
    for octave in range(2, 6):
        for note, offset in [('C',0), ('Ds',3), ('Fs',6), ('A',9)]:
            a,sr = sf.read(source / f'{note}{octave}.mp3')
            assert sr == RATE and len(a) > RATE * 5
            start = max(0, np.flatnonzero(abs(a).max(axis=1) > .003)[0] - 160)
            a = a[start:start+RATE*5]
            piano[12*(octave+1)+offset] = a / np.std(a[:RATE//3])

    def score(name, tempo, chords, melody, battle=False, loop=True):
        beat = 60 / tempo
        length = len(chords)*4
        mix = np.zeros((round((length*beat + (0 if loop else 3))*RATE),2))
        def play(pos, pitch, beats, gain):
            sample = min(piano, key=lambda key: abs(key-pitch))
            wave = piano[sample]
            step = 2**((pitch-sample)/12)
            x = np.arange(0, min(len(wave)-1, beats*beat*RATE*step), step)
            y = np.column_stack([np.interp(x, np.arange(len(wave)), c) for c in wave.T])
            tail = min(len(y)//2, int(.31*RATE))
            y[-tail:] *= np.cos(np.linspace(0,np.pi/2,tail))[:,None]**2
            y *= gain * rng.uniform(.93,1.04)
            i = round((beat*pos + rng.uniform(.001,.015))*RATE)
            n = min(len(y),len(mix)-i)
            mix[i:i+n] += y[:n]
            if loop:
                mix[:len(y)-n] += y[n:]
        for bar,(bass,third,fifth) in enumerate(chords):
            pos = bar*4
            play(pos,bass,1.8 if battle else 3.25,.59)
            play(pos+1,fifth,1.3,.34)
            play(pos+1.025,third+12,1.4,.28)
            if battle:
                play(pos+2,bass+12,.85,.46)
                play(pos+3,fifth,.74,.4)
                play(pos+3.02,third+12,.8,.29)
            elif bar%2==0:
                play(pos+2.6,third+12,1.9,.27)
            phrase = melody[bar % len(melody)]
            for j,(offset,pitch) in enumerate(phrase):
                gap = (phrase[j+1][0] if j+1<len(phrase) else 4.2)-offset
                play(pos+offset,pitch,min(3,gap+.36),.76 if j else .87)
        if not loop:
            mix[-RATE:] *= np.linspace(1,0,RATE)[:,None]
        store(root/'bgm'/(name+'_1.wav'),mix,-5,loop)

    C,F,G,Am,Dm,Em = (48,52,55),(41,45,48),(43,47,50),(45,48,52),(50,53,57),(52,55,59)
    score('CAMP_PLANNING',86,[C,F,C,G,Am,F,Dm,G,C,Em,F,C,Dm,G,F,C],[
        [(0,64),(1.5,67),(2,72)],[(.5,69),(2,67),(3,65)],[(0,64),(2,60),(2.5,62)],[(0,67)],
        [(1,72),(2,76),(3.5,74)],[(0,72),(2,69)],[(.5,65),(2,64),(3,62)],[(0,67),(3,62)],
        [(0,64),(1.5,67),(2,72)],[(.5,71),(2,67)],[(0,69),(1,72),(2.5,76)],[(0,74),(1,72),(2,67)],
        [(0,65),(1.5,69),(2,74)],[(0,71),(2,67),(3,62)],[(0,65),(2,64),(3,62)],[(0,60)]])
    score('BATTLE_CLASH',116,[C,G,Am,F,Dm,G,F,C,C,Em,F,G,Am,Dm,G,C],[
        [(0,67),(.5,72),(1.5,76),(3,72)],[(0,74),(1,71),(2.5,67)],
        [(0,69),(.5,72),(2,76),(3,79)],[(0,77),(2,72)],
        [(0,74),(1.5,69),(2,65),(3,69)],[(0,71),(1,67),(2,74)],
        [(0,72),(1,69),(2.5,65)],[(0,64),(2,67),(3,72)],
        [(0,76),(.5,72),(1.5,67),(3,64)],[(0,67),(1.5,71),(2,76)],
        [(0,77),(1,76),(2,72),(3,69)],[(0,74),(2,71)],
        [(0,72),(1.5,76),(2,81)],[(0,77),(1,74),(2.5,69)],
        [(0,67),(.5,71),(1,74),(2,79)],[(0,76),(1,72)]],True)
    score('victory_fanfare',122,[G,C],[[(0,67),(.5,71),(1,74),(2,79)],[(0,76),(.5,79),(1,84)]],False,False)
    score('defeat_toll',88,[Dm,Am],[[(0,69),(1.5,65),(2,62)],[(0,60)]],False,False)


def effects():
    # 一次纸边分离，短擦过，再收住。无低频滑音、敲击振子或音高弯曲。
    for i in range(1,4):
        t = clock(.15 + i*.006)
        paper = air(t, 3350+120*i, 1180)
        grain = air(t, 1820+80*i, 520)
        edge = .015 + .002*i
        rub = np.exp(-((t-.061)/.033)**2) * (.84+.12*air(t,115,62))
        flick = np.exp(-((t-edge)/.006)**2)+.58*np.exp(-((t-.104)/.008)**2)
        y = (paper*.61+grain*.49)*rub + (grain+.45*paper)*flick
        store(root/'sfx_ui'/f'card_draw_{i}.wav',y,-7)


def orbs():
    for p in sorted((root/'sfx_orb').glob('*.wav')):
        k = p.stem
        t = clock(.78 if 'gather' in k or 'kill' in k else .42)
        f = rng.uniform(.91,1.07)
        if 'gather' in k:
            y = np.sin(np.pi*t/t[-1])**2*(.28*air(t,410,170)+np.sin(TAU*f*(190*t+80*t*t))+.35*np.sin(TAU*433*t))
        elif 'launch' in k:
            y = air(t,620*f,365)*np.exp(-((t-.135)/.084)**2)+.63*ring(t,143*f,.12,.04,200)
        else:
            y = ring(t,94*f,.125,.003,106)+.5*ring(t,181*f,.072,.003,60)+.24*air(t,780,460)*np.exp(-t/.041)
            if 'shield' in k:
                y += sum(.29*ring(t,h*f,.095,.002) for h in (540,901,1462,2170))
            if 'kill' in k:
                y += .8*ring(t,68,.29,.01)+.43*ring(t,297,.31,.021)
        store(p,y,-6)


def voices():
    import sherpa_onnx as so
    m = source / 'vits-zh-aishell3'
    cfg = so.OfflineTtsVitsModelConfig(model=str(m/'vits-aishell3.onnx'),tokens=str(m/'tokens.txt'),
        lexicon=str(m/'lexicon.txt'),noise_scale=.48,noise_scale_w=.42)
    tts = so.OfflineTts(so.OfflineTtsConfig(model=so.OfflineTtsModelConfig(vits=cfg,num_threads=3)))
    lines = {row[0]:row[1] for row in csv.reader(Path('Content/i18n/ui.csv').read_text('utf8').splitlines())}
    profiles = {'slime':(1,1.03,1.09),'gnoll':(21,1.09,1.0),'iron_lord':(10,1.07,.92)}
    vocab = {l.split()[0] for l in (m/'lexicon.txt').read_text('utf8').splitlines() if l.strip()}
    for p in sorted((root/'vo_enemy').glob('*.wav')):
        actor, act, variant = p.stem.rsplit('_',2)
        sid,speed,ratio = profiles[actor]
        text = lines['voice.'+p.stem]
        assert all(c in vocab or c in '，！。？…' for c in text), text
        a = np.array(tts.generate(text.replace('……','。'),sid=sid,speed=speed).samples)
        sr = tts.sample_rate
        ids = np.where(abs(a)>abs(a).max()*.012)[0]
        a = a[max(0,ids[0]-sr//24):ids[-1]+sr//12]
        # 频域带限重采样，保持原声线；只轻微调整角色音高。
        a = np.pad(a,(sr//80,sr//50))
        n = round(len(a)*RATE/(sr*ratio))
        y = np.fft.irfft(np.fft.rfft(a),n=n)*n/len(a)
        y = np.tanh(y/np.std(y)/4)
        store(p,y,-5)
        print(p.stem,text,sid,round(n/RATE,2))


def audit(label):
    events = json.loads(Path('Content/data/audio_manifest.json').read_text('utf8'))['events']
    source.mkdir(exist_ok=True, parents=True)
    with (source/(label+'.csv')).open('w',newline='',encoding='utf8') as out:
        rows = csv.writer(out)
        rows.writerow('event,bus,path,seconds,peak_dBFS,rms_dBFS,clipped,seam_delta,above_5k_pct'.split(','))
        for k,e in events.items():
            for path in e['variants']:
                with wave.open(path.removeprefix('res://'),'rb') as w:
                    assert w.getsampwidth()==2 and w.getframerate() in (44100,48000)
                    a = np.frombuffer(w.readframes(w.getnframes()),'<i2').astype(float).reshape(-1,w.getnchannels())/32768
                    peak, rms = abs(a).max(), np.mean(a*a)**.5
                    clipped = int((abs(a)>=32767/32768).sum())
                    power = abs(np.fft.rfft(a,axis=0))**2
                    hf = power[int(len(a)*5000/w.getframerate()):].sum()/power.sum()
                    rows.writerow([k,e['bus'],path,round(len(a)/w.getframerate(),3),round(20*np.log10(peak),2),
                                   round(20*np.log10(rms),2),clipped,round(abs(a[-1]-a[0]).max(),5),round(100*hf,4)])
                    if label=='after':
                        assert .0001<rms<=peak<.99 and not clipped, path


if __name__=='__main__':
    if '--piano' in sys.argv:
        music()
    if '--render' in sys.argv:
        if not (report/'before_audio.csv').exists():
            audit('before_audio')
        music()
        effects()
        voices()
    if '--orbs' in sys.argv:
        orbs()
    audit('after')

