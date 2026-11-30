using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.Modes;

namespace G29Trainer.Scenes;

/// <summary>O que as cenas compartilham: configurações, recordes, volante e navegação.</summary>
public sealed class SceneContext(Settings settings, Records records, History history, WheelDevice device, GameContext game, Action<Scene> go)
{
    // Primary constructor (C# 12): os parâmetros acima viram propriedades somente leitura aqui.
    public Settings Settings { get; } = settings;
    public Records Records { get; } = records;
    public History History { get; } = history;
    public WheelDevice Device { get; } = device;
    public GameContext Game { get; } = game;
    public WheelState In => Game.In;
    public IAudio Audio => Game.Audio;

    /// <summary>O menu é uma instância só, para lembrar o item focado entre visitas.</summary>
    public Scene Menu { get; set; } = null!;

    /// <summary>Troca de cena. A troca acontece no fim do Update atual, nunca no meio do frame.</summary>
    public void Go(Scene next) => go(next);
}

/// <summary>
/// Base das cenas. Ordem por frame: ações adiadas → Update → Draw.
/// Botões em modo imediato só sabem que foram clicados durante o Draw; em vez de mudar
/// o estado ali, a cena chama Defer e a ação roda no começo do próximo Update.
/// </summary>
public abstract class Scene(SceneContext ctx)
{
    protected SceneContext Ctx { get; } = ctx;
    protected Settings S => Ctx.Settings;
    protected WheelDevice Device => Ctx.Device;
    protected WheelState In => Ctx.In;
    protected IAudio Audio => Ctx.Audio;

    /// <summary>
    /// Se o App toca os bipes de navegação (setas, confirmar, voltar) nesta cena.
    /// A partida desliga: no teclado, as setas também dirigem e aceleram.
    /// </summary>
    public virtual bool NavSounds => true;

    readonly List<Action> deferred = new();

    /// <summary>Chamado quando a cena passa a ser a atual.</summary>
    public virtual void Enter() { }
    /// <summary>Chamado quando outra cena assume.</summary>
    public virtual void Exit() { }

    public abstract void Update(float dt);
    public abstract void Draw();

    protected void Defer(Action action) => deferred.Add(action);

    /// <summary>Roda as ações pedidas no Draw do frame anterior.</summary>
    public void RunDeferred()
    {
        if (deferred.Count == 0) return;
        // copia antes: uma ação pode adiar outra
        Action[] now = deferred.ToArray();
        deferred.Clear();
        foreach (Action a in now) a();
    }
}
