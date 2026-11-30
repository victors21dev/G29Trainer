namespace G29Trainer.Modes;

/// <summary>Trechos de pista do "siga a linha".</summary>
public enum PieceKind { Reta, CurvaLonga, Grampo, Chicane, S }

/// <summary>
/// Traçado do "siga a linha": trechos de pista em sequência, cada um saindo e voltando ao centro.
/// O ângulo-alvo liga pontos-chave com curva cosseno (sem quinas: o volante nunca precisa de tranco).
/// O "tempo de pista" x anda mais rápido nas dificuldades maiores (x = t · ritmo).
/// </summary>
public sealed class LineTrack
{
    /// <param name="Dir">+1 direita, -1 esquerda (0 na reta).</param>
    public readonly record struct Piece(PieceKind Kind, int Dir, float Start, float End);

    readonly List<(float X, float Deg)> keys = new() { (0f, 0f) };
    readonly List<Piece> pieces = new();

    public IReadOnlyList<Piece> Pieces => pieces;
    public float Amplitude { get; }

    LineTrack(float amplitude) => Amplitude = amplitude;

    /// <summary>Gera trechos até cobrir <paramref name="length"/> segundos de pista (com sobra para a prévia).</summary>
    public static LineTrack Generate(float amplitude, float length, int seed)
    {
        var t = new LineTrack(amplitude);
        var rng = new Random(seed);
        t.Add(PieceKind.Reta, 0, (1.2f, 0f));
        PieceKind prev = PieceKind.Reta;
        while (t.keys[^1].X < length + 5f)
        {
            PieceKind k;
            do k = (PieceKind)rng.Next(5); while (k == prev);
            prev = k;
            int d = rng.Next(2) == 0 ? -1 : 1;
            float a = amplitude;
            switch (k)
            {
                case PieceKind.Reta:
                    t.Add(k, 0, (1.2f + (float)rng.NextDouble() * 0.8f, 0f));
                    break;
                case PieceKind.CurvaLonga:
                    t.Add(k, d, (0.8f, 0.5f * a * d), (1.5f, 0.5f * a * d), (0.8f, 0f));
                    break;
                case PieceKind.Grampo:
                    t.Add(k, d, (0.6f, 0.95f * a * d), (0.7f, 0.95f * a * d), (0.6f, 0f));
                    break;
                case PieceKind.Chicane:
                    // 0,6 s por lado: a virada mais rápida da pista (~420°/s no normal)
                    t.Add(k, d, (0.6f, 0.6f * a * d), (0.6f, -0.6f * a * d), (0.6f, 0f));
                    break;
                default:
                    t.Add(k, d, (0.9f, 0.45f * a * d), (1.0f, -0.45f * a * d), (0.9f, 0f));
                    break;
            }
        }
        return t;
    }

    /// <summary>Cada passo é (duração, ângulo no fim do passo).</summary>
    void Add(PieceKind kind, int dir, params (float Dur, float Deg)[] steps)
    {
        float start = keys[^1].X;
        foreach ((float dur, float deg) in steps) keys.Add((keys[^1].X + dur, deg));
        pieces.Add(new Piece(kind, dir, start, keys[^1].X));
    }

    /// <summary>Ângulo-alvo (graus) no tempo de pista x.</summary>
    public float At(float x)
    {
        if (x <= 0f) return 0f;
        for (int i = 1; i < keys.Count; i++)
        {
            if (x > keys[i].X) continue;
            var (x0, d0) = keys[i - 1];
            var (x1, d1) = keys[i];
            float u = (x - x0) / (x1 - x0);
            return d0 + (d1 - d0) * (1f - MathF.Cos(MathF.PI * u)) / 2f;
        }
        return 0f;
    }

    /// <summary>Trecho em x (ou o último, depois do fim).</summary>
    public Piece PieceAt(float x)
    {
        foreach (Piece p in pieces)
            if (x < p.End) return p;
        return pieces[^1];
    }

    /// <summary>Próximo trecho que não é reta, depois de x (para o aviso "PRÓXIMA").</summary>
    public Piece? NextCorner(float x)
    {
        foreach (Piece p in pieces)
            if (p.Start > x && p.Kind != PieceKind.Reta) return p;
        return null;
    }

    public static string Name(Piece p)
    {
        string side = p.Dir > 0 ? " à direita" : p.Dir < 0 ? " à esquerda" : "";
        return p.Kind switch
        {
            PieceKind.Reta => "Reta",
            PieceKind.CurvaLonga => "Curva longa" + side,
            PieceKind.Grampo => "Grampo" + side,
            PieceKind.Chicane => "Chicane" + (p.Dir > 0 ? " (direita primeiro)" : " (esquerda primeiro)"),
            _ => "S" + (p.Dir > 0 ? " (direita primeiro)" : " (esquerda primeiro)"),
        };
    }
}
