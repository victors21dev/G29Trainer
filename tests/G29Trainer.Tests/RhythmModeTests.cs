using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.Modes;
using Xunit;

namespace G29Trainer.Tests;

sealed class RhythmRig
{
    public const float Dt = 1f / 120f;
    public readonly Settings S;
    public readonly FakeFfb Ffb = new();
    public readonly FakeAudio Audio = new();
    public readonly WheelState In = new() { Connected = true };
    public readonly GameContext C;
    public readonly RhythmMode M = new();

    public RhythmRig(Difficulty d = Difficulty.Normal)
    {
        S = new Settings { Difficulty = d, Duration = 30 };
        C = new GameContext(S, Ffb, Audio) { In = In };
    }

    public void Play(Func<float, float, float> driver)
    {
        for (int i = 0; i < (int)(40f / Dt) && !M.Finished; i++)
        {
            In.WheelDeg = driver(M.T, M.Target);
            M.Update(Dt, C);
        }
        Assert.True(M.Finished);
    }
}

public class RhythmModeTests
{
    [Theory]
    [InlineData(Difficulty.Facil)]
    [InlineData(Difficulty.Normal)]
    [InlineData(Difficulty.Dificil)]
    public void Notas_comecam_nas_batidas_e_nao_se_sobrepoem(Difficulty d)
    {
        var s = new Settings { Difficulty = d, Duration = 60 };
        var notes = RhythmMode.Generate(s, 180f, 1337);
        float spb = 60f / RhythmMode.BpmFor(d);

        Assert.NotEmpty(notes);
        foreach (var n in notes)
        {
            float beats = n.Time / spb;
            Assert.True(MathF.Abs(beats * 2f - MathF.Round(beats * 2f)) < 1e-3f, "fora da grade: " + beats); // tempo ou meio tempo
        }
        for (int i = 1; i < notes.Count; i++)
            Assert.True(notes[i].Time >= notes[i - 1].Time + notes[i - 1].Dur, "notas sobrepostas");
    }

    [Fact]
    public void Tem_os_tres_tipos_de_nota()
    {
        var notes = RhythmMode.Generate(new Settings { Duration = 60 }, 180f, 1337);
        Assert.Contains(notes, n => n.Kind == RhythmMode.NoteKind.Hold);
        Assert.Contains(notes, n => n.Kind == RhythmMode.NoteKind.Slide);
        Assert.Contains(notes, n => n.Kind == RhythmMode.NoteKind.Tap);
    }

    [Fact]
    public void Dificuldade_mais_alta_tem_mais_notas_e_mais_rapidas()
    {
        int Count(Difficulty d) => RhythmMode.Generate(new Settings { Difficulty = d, Duration = 60 }, 180f, 1337).Count;
        Assert.True(Count(Difficulty.Dificil) > Count(Difficulty.Normal));
        Assert.True(Count(Difficulty.Normal) > Count(Difficulty.Facil));
    }

    [Fact]
    public void Seguir_o_alvo_acerta_tudo_inclusive_os_deslizes()
    {
        var r = new RhythmRig();
        r.Play((_, target) => target);

        Assert.True(r.M.AccuracyPct >= 95f, "precisão " + r.M.AccuracyPct);
        Assert.Equal(0, r.M.Misses);
    }

    [Fact]
    public void Ficar_parado_no_deslize_erra()
    {
        // só as notas de deslizar, seguindo apenas o ângulo inicial delas
        var r = new RhythmRig();
        r.Play((t, target) =>
        {
            var n = r.M.Notes?.FirstOrDefault(x => t >= x.Time && t <= x.Time + x.Dur);
            return n != null && n.Kind == RhythmMode.NoteKind.Slide ? n.Angle : target;
        });
        Assert.True(r.M.AccuracyPct < 95f);
    }

    [Fact]
    public void Musica_segue_o_relogio_da_partida_e_so_toca_valendo()
    {
        var r = new RhythmRig();
        r.Play((_, target) => target);

        Assert.NotEmpty(r.Audio.MusicCalls);
        Assert.All(r.Audio.MusicCalls, m => Assert.True(m.SongTime >= 0f));
        Assert.All(r.Audio.MusicCalls, m => Assert.Equal(120f, m.Bpm));
        Assert.True(r.Audio.MusicCalls[^1].SongTime > 20f);
    }

    [Fact]
    public void Volante_da_um_tranco_leve_a_cada_compasso()
    {
        var r = new RhythmRig();
        r.Play((_, target) => target);

        int beats = r.Ffb.Bumps.Count(b => Math.Abs(b) == 8);
        // ~30 s a 120 BPM = 15 compassos
        Assert.InRange(beats, 12, 16);
    }

    [Fact]
    public void Resultado_usa_a_chave_nova()
    {
        var r = new RhythmRig();
        r.Play((_, target) => target);
        Assert.Equal("rhythm-v2", r.M.Result(r.C).ModeKey);
        Assert.Equal("rhythm-v2", ModeCatalog.Get("rhythm").RecordKeyFor(r.S));
    }
}

public class MusicSynthTests
{
    [Fact]
    public void Silencio_antes_do_comeco_e_som_depois_dentro_dos_limites()
    {
        Assert.Equal(0f, MusicSynth.Sample(-0.1, 120f, 0.5f));
        var rng = new Random(1);
        double sum = 0;
        int n = 44100 * 4;
        for (int i = 0; i < n; i++)
        {
            float v = MusicSynth.Sample(i / 44100.0, 120f, (float)rng.NextDouble() * 2f - 1f);
            Assert.InRange(v, -1f, 1f);
            sum += v * v;
        }
        Assert.True(Math.Sqrt(sum / n) > 0.05, "música baixa demais");
    }

    [Fact]
    public void O_tempo_bate_mais_forte_que_o_meio_do_tempo()
    {
        // energia logo depois de cada tempo (bumbo) contra a do meio do tempo
        float Energy(double offset)
        {
            double e = 0;
            for (int beat = 0; beat < 16; beat++)
                for (int i = 0; i < 441; i++) // 10 ms
                {
                    double t = beat * 0.5 + offset + i / 44100.0;
                    float v = MusicSynth.Sample(t, 120f, 0f);
                    e += v * v;
                }
            return (float)e;
        }
        Assert.True(Energy(0.0) > Energy(0.4) * 2f);
    }
}
