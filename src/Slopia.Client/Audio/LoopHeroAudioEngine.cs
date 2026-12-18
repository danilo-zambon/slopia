using Microsoft.Xna.Framework.Audio;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Client.Audio;

public enum RetroSfx
{
    UiClick,
    Footstep,
    AttackSlash,
    CritHit,
    MagicCast,
    HealShield,
    DefendBlock,
    TakeDamage,
    TelegraphWarn,
    InterruptClang,
    DomainExpand,
    LevelUp,
    LootPickup,
    Victory,
    Defeat,
    ChatPing,
    DoorOpen,
    DoorClose,
    ChestOpen
}

/// <summary>
/// Motor de áudio procedural cross-platform (Windows + Linux via MonoGame OpenAL)
/// com estética chiptune / dark-synth 16-bit inspirada em Loop Hero:
/// - Trilha de exploração sombria/melancólica em Ré menor (com eco e arpejos)
/// - Trilha de combate enérgica em Mi menor / Frígio com bateria retrô
/// - Efeitos sonoros táteis para passos, ataques, críticos, magias, curas, telegraphs e UI
/// </summary>
public enum MusicContext : byte
{
    Explore = 0,
    Town = 1,
    Dungeon = 2,
    Battle = 3,
    BossRaid = 4,
    PvpFrontier = 5
}

public sealed class LoopHeroAudioEngine : IDisposable
{
    private const int SampleRate = 22050;

    private readonly Dictionary<RetroSfx, SoundEffect> _sfx = [];
    private readonly Dictionary<MusicContext, SoundEffect> _bgmEffects = [];
    private readonly Dictionary<MusicContext, SoundEffectInstance> _bgmInstances = [];
    private MusicContext? _activeContext;

    private bool _initialized;
    private bool _disposed;
    private bool _isMuted;
    private float _bgmVolume = 0.26f;
    private float _sfxVolume = 0.46f;
    private readonly Random _pitchRng = new();

    public bool IsAvailable { get; private set; }
    public bool IsMuted => _isMuted;
    public float BgmVolume => _bgmVolume;
    public float SfxVolume => _sfxVolume;

    public void SetBgmVolume(float volume)
    {
        _bgmVolume = Math.Clamp(volume, 0f, 1f);
        ApplyVolumes();
    }

    public void SetSfxVolume(float volume)
    {
        _sfxVolume = Math.Clamp(volume, 0f, 1f);
        PlaySfx(RetroSfx.UiClick, 0f, 0.7f);
    }

    public void Initialize()
    {
        if (_initialized || _disposed)
            return;

        _initialized = true;
        try
        {
            BuildSfxBank();
            RegisterTrack(MusicContext.Explore, GenerateExploreLoop());
            RegisterTrack(MusicContext.Battle, GenerateBattleLoop());
            RegisterTrack(MusicContext.Town, GenerateTownLoop());
            RegisterTrack(MusicContext.Dungeon, GenerateDungeonLoop());
            RegisterTrack(MusicContext.BossRaid, GenerateBossRaidLoop());
            RegisterTrack(MusicContext.PvpFrontier, GeneratePvpLoop());

            IsAvailable = true;
        }
        catch
        {
            IsAvailable = false;
        }
    }

    private void RegisterTrack(MusicContext ctx, float[] samples)
    {
        var fx = CreateSoundEffect(samples);
        var inst = fx.CreateInstance();
        inst.IsLooped = true;
        inst.Volume = _isMuted ? 0f : _bgmVolume;
        _bgmEffects[ctx] = fx;
        _bgmInstances[ctx] = inst;
    }

    public void ToggleMute()
    {
        _isMuted = !_isMuted;
        ApplyVolumes();
        if (!_isMuted)
            PlaySfx(RetroSfx.UiClick);
    }

    public void UpdateMusic(bool inBattle) =>
        UpdateMusic(inBattle ? MusicContext.Battle : MusicContext.Explore);

    public void UpdateMusic(MusicContext context)
    {
        if (!IsAvailable || _disposed)
            return;

        if (_activeContext == context)
            return;

        _activeContext = context;
        try
        {
            foreach (var (ctx, inst) in _bgmInstances)
            {
                if (ctx == context)
                {
                    inst.Volume = _isMuted ? 0f : _bgmVolume;
                    if (inst.State != SoundState.Playing)
                        inst.Play();
                }
                else if (inst.State == SoundState.Playing)
                {
                    inst.Stop();
                }
            }
        }
        catch
        {
            // Ignora falha transitória de áudio
        }
    }

    public void PlaySfx(RetroSfx kind, float pitchJitter = 0f, float volumeScale = 1f)
    {
        if (!IsAvailable || _isMuted || _disposed)
            return;

        if (!_sfx.TryGetValue(kind, out var fx))
            return;

        try
        {
            var pitch = pitchJitter > 0f
                ? (float)((_pitchRng.NextDouble() * 2.0 - 1.0) * pitchJitter)
                : 0f;
            var vol = Math.Clamp(_sfxVolume * volumeScale, 0f, 1f);
            fx.Play(vol, Math.Clamp(pitch, -0.5f, 0.5f), 0f);
        }
        catch
        {
            // Ignora erro de reprodução
        }
    }

    public void PlayBattleVisualEvent(BattleVisualEventDto ev)
    {
        if (!IsAvailable || _isMuted || _disposed)
            return;

        if (ev.IsCrit)
        {
            PlaySfx(RetroSfx.CritHit, 0.05f, 1.0f);
            return;
        }

        switch (ev.Kind.ToLowerInvariant())
        {
            case "slash":
            case "attack":
                PlaySfx(RetroSfx.AttackSlash, 0.08f, 0.9f);
                break;
            case "heal":
                PlaySfx(RetroSfx.HealShield, 0.04f, 0.9f);
                break;
            case "shield":
            case "defend":
            case "counter":
                PlaySfx(RetroSfx.DefendBlock, 0.05f, 0.85f);
                break;
            case "interrupt":
                PlaySfx(RetroSfx.InterruptClang, 0.04f, 1.0f);
                break;
            case "domain":
            case "transform":
            case "summon":
            case "anomaly":
            case "meteor":
                PlaySfx(RetroSfx.DomainExpand, 0.04f, 0.95f);
                break;
            case "fire":
            case "ice":
            case "lightning":
            case "magic":
            case "devour":
            case "chrono":
            case "curse":
            case "charge":
            case "mark":
                PlaySfx(RetroSfx.MagicCast, 0.07f, 0.88f);
                break;
            case "miss":
                PlaySfx(RetroSfx.Footstep, 0.12f, 0.55f);
                break;
            default:
                PlaySfx(RetroSfx.TakeDamage, 0.08f, 0.8f);
                break;
        }
    }

    private void ApplyVolumes()
    {
        if (!IsAvailable || _disposed)
            return;

        try
        {
            var vol = _isMuted ? 0f : _bgmVolume;
            foreach (var inst in _bgmInstances.Values)
                inst.Volume = vol;
        }
        catch
        {
            // Ignora erro de volume
        }
    }

    private void BuildSfxBank()
    {
        _sfx[RetroSfx.UiClick] = CreateSoundEffect(SynthToneSequence([(587.33, 0.028, Wave.Pulse25, 0.35), (880.0, 0.035, Wave.Triangle, 0.25)]));
        _sfx[RetroSfx.Footstep] = CreateSoundEffect(SynthFootstep());
        _sfx[RetroSfx.AttackSlash] = CreateSoundEffect(SynthSlash());
        _sfx[RetroSfx.CritHit] = CreateSoundEffect(SynthCrit());
        _sfx[RetroSfx.MagicCast] = CreateSoundEffect(SynthMagicCast());
        _sfx[RetroSfx.HealShield] = CreateSoundEffect(SynthToneSequence([
            (523.25, 0.055, Wave.Triangle, 0.42),
            (659.25, 0.055, Wave.Triangle, 0.42),
            (783.99, 0.065, Wave.Pulse25, 0.36),
            (1046.50, 0.120, Wave.Triangle, 0.35)
        ]));
        _sfx[RetroSfx.DefendBlock] = CreateSoundEffect(SynthToneSequence([
            (220.0, 0.04, Wave.Square, 0.38),
            (329.63, 0.09, Wave.Triangle, 0.42)
        ]));
        _sfx[RetroSfx.DoorOpen] = CreateSoundEffect(SynthToneSequence([
            (164.81, 0.045, Wave.Triangle, 0.34),
            (220.0, 0.055, Wave.Saw, 0.22),
            (293.66, 0.065, Wave.Triangle, 0.28)
        ]));
        _sfx[RetroSfx.DoorClose] = CreateSoundEffect(SynthToneSequence([
            (246.94, 0.04, Wave.Triangle, 0.30),
            (130.81, 0.07, Wave.Square, 0.36)
        ]));
        _sfx[RetroSfx.ChestOpen] = CreateSoundEffect(SynthToneSequence([
            (329.63, 0.05, Wave.Triangle, 0.36),
            (493.88, 0.06, Wave.Pulse25, 0.38),
            (659.25, 0.07, Wave.Pulse25, 0.40),
            (987.77, 0.14, Wave.Triangle, 0.42)
        ]));
        _sfx[RetroSfx.TakeDamage] = CreateSoundEffect(SynthTakeDamage());
        _sfx[RetroSfx.TelegraphWarn] = CreateSoundEffect(SynthToneSequence([
            (311.13, 0.09, Wave.Saw, 0.42),
            (0.0, 0.04, Wave.Sine, 0.0),
            (466.16, 0.13, Wave.Saw, 0.46)
        ]));
        _sfx[RetroSfx.InterruptClang] = CreateSoundEffect(SynthInterrupt());
        _sfx[RetroSfx.DomainExpand] = CreateSoundEffect(SynthDomainExpand());
        _sfx[RetroSfx.LevelUp] = CreateSoundEffect(SynthToneSequence([
            (587.33, 0.07, Wave.Pulse25, 0.42),
            (739.99, 0.07, Wave.Pulse25, 0.42),
            (880.00, 0.08, Wave.Pulse25, 0.45),
            (1174.66, 0.22, Wave.Triangle, 0.48)
        ]));
        _sfx[RetroSfx.LootPickup] = CreateSoundEffect(SynthToneSequence([
            (987.77, 0.055, Wave.Pulse25, 0.36),
            (1318.51, 0.11, Wave.Triangle, 0.40)
        ]));
        _sfx[RetroSfx.Victory] = CreateSoundEffect(SynthToneSequence([
            (523.25, 0.08, Wave.Pulse25, 0.42),
            (659.25, 0.08, Wave.Pulse25, 0.42),
            (783.99, 0.08, Wave.Pulse25, 0.44),
            (1046.50, 0.24, Wave.Pulse25, 0.46)
        ]));
        _sfx[RetroSfx.Defeat] = CreateSoundEffect(SynthToneSequence([
            (392.00, 0.12, Wave.Pulse25, 0.40),
            (349.23, 0.12, Wave.Pulse25, 0.38),
            (311.13, 0.14, Wave.Triangle, 0.38),
            (261.63, 0.28, Wave.Triangle, 0.35)
        ]));
        _sfx[RetroSfx.ChatPing] = CreateSoundEffect(SynthToneSequence([
            (740.0, 0.032, Wave.Sine, 0.22),
            (987.77, 0.045, Wave.Sine, 0.18)
        ]));
    }

    // ==================== TRILHAS ESTILO LOOP HERO ====================

    /// <summary>
    /// Loop atmosférico de exploração (106 BPM, Ré menor / Dórico, 8 compassos = ~18,1s)
    /// Baixo pulsante + arpejo sombrio com eco + pad + percussão lo-fi.
    /// </summary>
    private static float[] GenerateExploreLoop()
    {
        const double bpm = 106.0;
        const double stepSec = 60.0 / bpm / 2.0; // colcheias (8th notes)
        const int totalSteps = 64; // 8 compassos de 4/4
        var totalSamples = (int)(totalSteps * stepSec * SampleRate);
        var mix = new float[totalSamples];

        // Progressão sombria em Ré menor: Dm - C - Bb - A - Dm - F - Gm - A
        int[] bassMidi =
        [
            38,38,45,38, 38,38,41,38, // Dm
            36,36,43,36, 36,36,40,36, // C
            34,34,41,34, 34,34,38,34, // Bb
            33,33,40,33, 33,33,37,33, // A
            38,38,45,38, 38,41,45,41, // Dm
            41,41,48,41, 41,45,48,45, // F
            43,43,50,43, 43,46,50,46, // Gm
            45,45,40,37, 33,37,40,45  // A7 retorno
        ];

        // Melodia melancólica arpejada estilo Loop Hero (0 = pausa)
        int[] leadMidi =
        [
            62, 0, 65, 69,  70, 0, 69, 65,
            60, 0, 64, 67,  69, 0, 67, 64,
            58, 0, 62, 65,  69, 0, 65, 62,
            57, 0, 61, 64,  69, 0, 64, 0,
            62, 69, 74, 0,  72, 70, 69, 65,
            65, 69, 72, 0,  70, 69, 65, 60,
            62, 67, 70, 74, 72, 70, 67, 62,
            64, 0, 61, 64,  69, 64, 61, 57
        ];

        // Acorde pad por compasso (8 compassos)
        int[][] padChords =
        [
            [50, 53, 57], // Dm
            [48, 52, 55], // C
            [46, 50, 53], // Bb
            [45, 49, 52], // A
            [50, 53, 57], // Dm
            [53, 57, 60], // F
            [55, 58, 62], // Gm
            [45, 52, 55]  // A7
        ];

        var leadBuf = new float[totalSamples];
        var noiseRng = new Random(777);

        for (var step = 0; step < totalSteps; step++)
        {
            var start = (int)(step * stepSec * SampleRate);
            var len = Math.Min((int)(stepSec * SampleRate), totalSamples - start);
            if (len <= 0) continue;

            // 1. Sub-baixo pulsante (triângulo quente)
            var bFreq = MidiToFreq(bassMidi[step]);
            for (var i = 0; i < len; i++)
            {
                var t = (double)i / SampleRate;
                var env = Adsr(t, stepSec * 0.92, 0.008, 0.14);
                var s = SampleWave(Wave.Triangle, bFreq * t) * 0.34f
                      + SampleWave(Wave.Sine, bFreq * 0.5 * t) * 0.18f;
                mix[start + i] += s * env;
            }

            // 2. Melodia chiptune sombria (Pulse 25% + vibrato leve)
            var lNote = leadMidi[step];
            if (lNote > 0)
            {
                var lFreq = MidiToFreq(lNote);
                var noteDur = stepSec * 1.35;
                var noteLen = Math.Min((int)(noteDur * SampleRate), totalSamples - start);
                for (var i = 0; i < noteLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var vib = 1.0 + Math.Sin(2.0 * Math.PI * 5.2 * t) * 0.0035;
                    var env = Adsr(t, noteDur, 0.012, 0.24);
                    leadBuf[start + i] += SampleWave(Wave.Pulse25, lFreq * vib * t) * 0.22f * env;
                }
            }

            // 3. Percussão lo-fi suave (bumbo no 0/4, chimbal suave nos ímpares)
            var beatInBar = step % 8;
            if (beatInBar is 0 or 4)
            {
                var kickLen = Math.Min((int)(0.11 * SampleRate), totalSamples - start);
                for (var i = 0; i < kickLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var f = 115.0 * Math.Exp(-t * 24.0) + 42.0;
                    var env = (float)Math.Exp(-t * 22.0);
                    mix[start + i] += (float)Math.Sin(2.0 * Math.PI * f * t) * 0.26f * env;
                }
            }
            if (beatInBar % 2 == 1)
            {
                var hatLen = Math.Min((int)(0.035 * SampleRate), totalSamples - start);
                for (var i = 0; i < hatLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var env = (float)Math.Exp(-t * 75.0);
                    var n = (float)(noiseRng.NextDouble() * 2.0 - 1.0);
                    mix[start + i] += n * 0.055f * env;
                }
            }
        }

        // 4. Pad atmosférico suave de fundo (1 acorde por compasso)
        var barSamples = totalSamples / 8;
        for (var bar = 0; bar < 8; bar++)
        {
            var barStart = bar * barSamples;
            var chord = padChords[bar];
            var barDur = (double)barSamples / SampleRate;
            for (var i = 0; i < barSamples && barStart + i < totalSamples; i++)
            {
                var t = (double)i / SampleRate;
                var fade = MathF.Min(1f, (float)(t / 0.18)) * MathF.Min(1f, (float)((barDur - t) / 0.22));
                var sum = 0f;
                foreach (var n in chord)
                    sum += SampleWave(Wave.Sine, MidiToFreq(n) * t) * 0.075f;
                mix[barStart + i] += sum * MathF.Max(0f, fade);
            }
        }

        // 5. Eco/delay cavernoso na melodia (wrap-around para loop 100% contínuo!)
        var delaySamples = (int)(stepSec * 1.5 * SampleRate);
        for (var i = 0; i < totalSamples; i++)
        {
            var d1 = (i - delaySamples + totalSamples) % totalSamples;
            var d2 = (i - delaySamples * 2 + totalSamples) % totalSamples;
            mix[i] += leadBuf[i] + leadBuf[d1] * 0.34f + leadBuf[d2] * 0.14f;
        }

        ApplySoftLowPass(mix, 0.58f);
        Normalize(mix, 0.85f);
        return mix;
    }

    /// <summary>
    /// Loop de combate enérgico estilo Loop Hero (138 BPM, Mi menor / Frígio, 8 compassos = ~13,9s)
    /// </summary>
    private static float[] GenerateBattleLoop()
    {
        const double bpm = 138.0;
        const double stepSec = 60.0 / bpm / 2.0; // colcheias rápidas
        const int totalSteps = 64;
        var totalSamples = (int)(totalSteps * stepSec * SampleRate);
        var mix = new float[totalSamples];

        // Baixo galopante em Mi menor / Frígio (Em - Em - C - D - Em - G - F - B7)
        int[] bassMidi =
        [
            40,40,52,40, 40,43,47,40,
            40,40,52,40, 43,45,47,43,
            36,36,48,36, 36,40,43,36,
            38,38,50,38, 38,42,45,38,
            40,40,52,40, 40,43,47,52,
            43,43,55,43, 43,47,50,43,
            41,41,53,41, 41,45,48,41,
            35,35,47,35, 39,42,47,42
        ];

        // Riff principal cortante estilo batalha de chefe chiptune
        int[] leadMidi =
        [
            64, 0, 67, 71,  72, 71, 67, 64,
            67, 0, 71, 74,  76, 0, 74, 71,
            72, 0, 67, 72,  76, 74, 72, 67,
            74, 0, 69, 74,  78, 0, 74, 69,
            76, 76, 74, 72, 71, 0, 67, 71,
            74, 74, 72, 71, 67, 0, 62, 67,
            72, 72, 71, 69, 65, 0, 69, 72,
            71, 0, 75, 78,  79, 78, 75, 71
        ];

        var noiseRng = new Random(1337);
        for (var step = 0; step < totalSteps; step++)
        {
            var start = (int)(step * stepSec * SampleRate);
            var len = Math.Min((int)(stepSec * SampleRate), totalSamples - start);
            if (len <= 0) continue;

            // 1. Baixo FM/dente-de-serra encorpado
            var bFreq = MidiToFreq(bassMidi[step]);
            for (var i = 0; i < len; i++)
            {
                var t = (double)i / SampleRate;
                var env = Adsr(t, stepSec * 0.86, 0.004, 0.08);
                var s = SampleWave(Wave.Saw, bFreq * t) * 0.24f
                      + SampleWave(Wave.Triangle, bFreq * t) * 0.24f;
                mix[start + i] += s * env;
            }

            // 2. Melodia agressiva em onda quadrada 25%/50%
            var lNote = leadMidi[step];
            if (lNote > 0)
            {
                var lFreq = MidiToFreq(lNote);
                var dur = stepSec * 0.95;
                var nLen = Math.Min((int)(dur * SampleRate), totalSamples - start);
                for (var i = 0; i < nLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var env = Adsr(t, dur, 0.005, 0.12);
                    var s = SampleWave(Wave.Pulse25, lFreq * t) * 0.23f
                          + SampleWave(Wave.Square, lFreq * 0.5 * t) * 0.08f;
                    mix[start + i] += s * env;
                }
            }

            // 3. Bateria retrô pulsante (kick 0/3/4, snare 2/6, hi-hat constante)
            var beat = step % 8;
            if (beat is 0 or 3 or 4)
            {
                var kLen = Math.Min((int)(0.10 * SampleRate), totalSamples - start);
                for (var i = 0; i < kLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var f = 145.0 * Math.Exp(-t * 30.0) + 46.0;
                    var env = (float)Math.Exp(-t * 24.0);
                    mix[start + i] += (float)Math.Sin(2.0 * Math.PI * f * t) * 0.34f * env;
                }
            }
            if (beat is 2 or 6)
            {
                var sLen = Math.Min((int)(0.09 * SampleRate), totalSamples - start);
                for (var i = 0; i < sLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var env = (float)Math.Exp(-t * 34.0);
                    var n = (float)(noiseRng.NextDouble() * 2.0 - 1.0);
                    var tone = (float)Math.Sin(2.0 * Math.PI * 195.0 * t);
                    mix[start + i] += (n * 0.22f + tone * 0.12f) * env;
                }
            }
            else
            {
                var hLen = Math.Min((int)(0.028 * SampleRate), totalSamples - start);
                for (var i = 0; i < hLen; i++)
                {
                    var t = (double)i / SampleRate;
                    var env = (float)Math.Exp(-t * 95.0);
                    var n = (float)(noiseRng.NextDouble() * 2.0 - 1.0);
                    mix[start + i] += n * 0.07f * env;
                }
            }
        }

        ApplySoftLowPass(mix, 0.65f);
        Normalize(mix, 0.85f);
        return mix;
    }

    // ==================== SINTETIZADORES DE SFX ====================

    private static float[] SynthFootstep()
    {
        var len = (int)(0.055 * SampleRate);
        var buf = new float[len];
        var rng = new Random(101);
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var env = (float)Math.Exp(-t * 58.0);
            var thud = (float)Math.Sin(2.0 * Math.PI * (95.0 - t * 450.0) * t) * 0.32f;
            var grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.18f;
            buf[i] = (thud + grit) * env;
        }
        ApplySoftLowPass(buf, 0.35f);
        return buf;
    }

    private static float[] SynthSlash()
    {
        var len = (int)(0.13 * SampleRate);
        var buf = new float[len];
        var rng = new Random(202);
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var env = (float)Math.Exp(-t * 22.0);
            var freq = 760.0 * Math.Exp(-t * 14.0) + 120.0;
            var swish = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.36f;
            var blade = SampleWave(Wave.Pulse25, freq * t) * 0.30f;
            buf[i] = (swish + blade) * env;
        }
        ApplySoftLowPass(buf, 0.62f);
        return buf;
    }

    private static float[] SynthCrit()
    {
        var len = (int)(0.24 * SampleRate);
        var buf = new float[len];
        var rng = new Random(303);
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var punchEnv = (float)Math.Exp(-t * 18.0);
            var boom = (float)Math.Sin(2.0 * Math.PI * (180.0 * Math.Exp(-t * 18.0) + 52.0) * t) * 0.52f;
            var crunch = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.30f * (float)Math.Exp(-t * 32.0);
            var arpFreq = t < 0.06 ? 880.0 : (t < 0.12 ? 1174.66 : 1567.98);
            var sparkle = SampleWave(Wave.Pulse25, arpFreq * t) * 0.28f * (float)Math.Exp(-t * 9.0);
            buf[i] = boom * punchEnv + crunch + sparkle;
        }
        Normalize(buf, 0.90f);
        return buf;
    }

    private static float[] SynthMagicCast()
    {
        var len = (int)(0.22 * SampleRate);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var env = Adsr(t, 0.22, 0.015, 0.12);
            var freq = 330.0 + t * 2400.0 + Math.Sin(2.0 * Math.PI * 26.0 * t) * 55.0;
            buf[i] = (SampleWave(Wave.Pulse25, freq * t) * 0.28f
                    + SampleWave(Wave.Triangle, freq * 1.5 * t) * 0.22f) * env;
        }
        return buf;
    }

    private static float[] SynthTakeDamage()
    {
        var len = (int)(0.14 * SampleRate);
        var buf = new float[len];
        var rng = new Random(404);
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var env = (float)Math.Exp(-t * 20.0);
            var freq = 185.0 * Math.Exp(-t * 10.0) + 60.0;
            buf[i] = (SampleWave(Wave.Saw, freq * t) * 0.34f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.22f) * env;
        }
        ApplySoftLowPass(buf, 0.48f);
        return buf;
    }

    private static float[] SynthInterrupt()
    {
        var len = (int)(0.19 * SampleRate);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var env = (float)Math.Exp(-t * 14.0);
            var s = SampleWave(Wave.Square, 1046.5 * t) * 0.28f
                  + SampleWave(Wave.Square, 783.99 * t) * 0.22f
                  + SampleWave(Wave.Saw, (480.0 * Math.Exp(-t * 12.0) + 110.0) * t) * 0.24f;
            buf[i] = s * env;
        }
        return buf;
    }

    private static float[] SynthDomainExpand()
    {
        var len = (int)(0.36 * SampleRate);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = (double)i / SampleRate;
            var env = Adsr(t, 0.36, 0.03, 0.20);
            var baseF = 110.0 + t * 180.0;
            var s = SampleWave(Wave.Saw, baseF * t) * 0.22f
                  + SampleWave(Wave.Pulse25, baseF * 2.0 * t) * 0.18f
                  + SampleWave(Wave.Triangle, baseF * 3.0 * t) * 0.16f;
            buf[i] = s * env;
        }
        ApplySoftLowPass(buf, 0.55f);
        return buf;
    }

    private enum Wave { Sine, Triangle, Square, Pulse25, Saw }

    private static float[] SynthToneSequence((double Freq, double Duration, Wave Wave, double Amp)[] notes)
    {
        var totalSamples = notes.Sum(n => (int)(n.Duration * SampleRate));
        var buf = new float[Math.Max(1, totalSamples)];
        var offset = 0;

        foreach (var (freq, dur, wave, amp) in notes)
        {
            var len = (int)(dur * SampleRate);
            if (freq > 0.0)
            {
                for (var i = 0; i < len && offset + i < buf.Length; i++)
                {
                    var t = (double)i / SampleRate;
                    var env = Adsr(t, dur, 0.005, dur * 0.45);
                    buf[offset + i] = SampleWave(wave, freq * t) * (float)amp * env;
                }
            }
            offset += len;
        }

        return buf;
    }

    private static float SampleWave(Wave wave, double cycles)
    {
        var frac = cycles - Math.Floor(cycles);
        return wave switch
        {
            Wave.Sine => (float)Math.Sin(2.0 * Math.PI * frac),
            Wave.Triangle => (float)(4.0 * Math.Abs(frac - 0.5) - 1.0),
            Wave.Square => frac < 0.5 ? 1f : -1f,
            Wave.Pulse25 => frac < 0.25 ? 1f : -0.65f,
            Wave.Saw => (float)(2.0 * frac - 1.0),
            _ => 0f
        };
    }

    private static float Adsr(double t, double totalDur, double attack, double release)
    {
        if (t < 0 || t > totalDur) return 0f;
        var a = attack > 0 ? Math.Min(1.0, t / attack) : 1.0;
        var r = release > 0 ? Math.Min(1.0, (totalDur - t) / release) : 1.0;
        return (float)(a * r);
    }

    private static double MidiToFreq(int midi) => 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);

    private static void ApplySoftLowPass(float[] buf, float alpha)
    {
        var prev = 0f;
        for (var i = 0; i < buf.Length; i++)
        {
            prev += alpha * (buf[i] - prev);
            buf[i] = prev;
        }
    }

    private static void Normalize(float[] buf, float targetPeak)
    {
        var peak = 0f;
        for (var i = 0; i < buf.Length; i++)
        {
            var a = MathF.Abs(buf[i]);
            if (a > peak) peak = a;
        }
        if (peak <= 0.0001f) return;
        var gain = targetPeak / peak;
        for (var i = 0; i < buf.Length; i++)
            buf[i] *= gain;
    }

    private static SoundEffect CreateSoundEffect(float[] samples)
    {
        var pcm = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var clamped = Math.Clamp(samples[i], -1f, 1f);
            var s = (short)(clamped * short.MaxValue);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return new SoundEffect(pcm, SampleRate, AudioChannels.Mono);
    }

    private static float[] GenerateTownLoop() =>
        GenerateProceduralTrack(
            bpm: 96,
            bars: 4,
            bassLine: [48, 48, 55, 55, 57, 57, 53, 55],
            leadLine: [72, 76, 79, 81, 79, 76, 74, 72, 74, 76, 79, 84, 83, 79, 76, 74],
            leadWave: Wave.Triangle,
            bassWave: Wave.Sine,
            addPercussion: false);

    private static float[] GenerateDungeonLoop() =>
        GenerateProceduralTrack(
            bpm: 86,
            bars: 4,
            bassLine: [36, 36, 39, 36, 43, 42, 39, 38],
            leadLine: [60, 0, 63, 62, 60, 0, 58, 60, 63, 0, 67, 66, 63, 62, 60, 0],
            leadWave: Wave.Pulse25,
            bassWave: Wave.Triangle,
            addPercussion: true);

    private static float[] GenerateBossRaidLoop() =>
        GenerateProceduralTrack(
            bpm: 152,
            bars: 4,
            bassLine: [40, 40, 41, 40, 43, 41, 40, 38],
            leadLine: [64, 65, 67, 71, 72, 71, 67, 65, 64, 67, 72, 76, 75, 72, 71, 67],
            leadWave: Wave.Saw,
            bassWave: Wave.Square,
            addPercussion: true);

    private static float[] GeneratePvpLoop() =>
        GenerateProceduralTrack(
            bpm: 136,
            bars: 4,
            bassLine: [45, 45, 48, 45, 50, 48, 47, 45],
            leadLine: [69, 72, 76, 72, 74, 71, 69, 0, 69, 74, 77, 76, 74, 72, 71, 69],
            leadWave: Wave.Pulse25,
            bassWave: Wave.Saw,
            addPercussion: true);

    private static float[] GenerateProceduralTrack(
        double bpm,
        int bars,
        int[] bassLine,
        int[] leadLine,
        Wave leadWave,
        Wave bassWave,
        bool addPercussion)
    {
        var steps = bars * 16;
        var stepSec = 60.0 / bpm / 4.0;
        var totalSamples = (int)(steps * stepSec * SampleRate);
        var buf = new float[totalSamples];

        for (var st = 0; st < steps; st++)
        {
            var startIdx = (int)(st * stepSec * SampleRate);
            var len = Math.Min(totalSamples - startIdx, (int)(stepSec * SampleRate));

            var leadMidi = leadLine[st % leadLine.Length];
            var bassMidi = bassLine[(st / 2) % bassLine.Length];
            var leadFreq = leadMidi > 0 ? MidiToFreq(leadMidi) : 0;
            var bassFreq = bassMidi > 0 ? MidiToFreq(bassMidi) : 0;

            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var env = Adsr(t, stepSec, 0.008, 0.045);
                var sample = 0f;
                if (leadFreq > 0)
                    sample += SampleWave(leadWave, leadFreq * t) * 0.24f * env;
                if (bassFreq > 0)
                    sample += SampleWave(bassWave, bassFreq * t) * 0.28f * Adsr(t, stepSec, 0.006, 0.02);
                if (addPercussion && (st % 4 == 0) && t < 0.06)
                    sample += MathF.Sin((float)(2 * Math.PI * (120 - t * 1400) * t)) * (float)(1.0 - t / 0.06) * 0.26f;
                buf[startIdx + i] += sample;
            }
        }

        ApplySoftLowPass(buf, 0.38f);
        Normalize(buf, 0.72f);
        return buf;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            foreach (var inst in _bgmInstances.Values)
            {
                inst.Stop();
                inst.Dispose();
            }
            _bgmInstances.Clear();
            foreach (var fx in _bgmEffects.Values)
                fx.Dispose();
            _bgmEffects.Clear();
            foreach (var fx in _sfx.Values)
                fx.Dispose();
            _sfx.Clear();
        }
        catch
        {
            // Ignora erros ao liberar recursos OpenAL no encerramento
        }
    }
}
