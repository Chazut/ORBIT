using EFT;
using System.Runtime.CompilerServices;

namespace SAIN.SAINComponent.Classes;

public class BotBase(BotOwner owner)
{
    public BotOwner BotOwner { get; } = owner;
}

// The installed SAIN 4.5.1 activation and mover cleanup sequence, with engine-independent state.
// Production patches are applied by Harmony, including the private target and finalizer state.
public class SAINActivationClass(BotOwner owner) : BotBase(owner)
{
    public bool GameEnding { get; set; }
    public bool BotActive { get; private set; } = true;
    public int PathCancellations;
    public int AdsResets;
    public Action DuringCleanup;

    public void ManualUpdate() => CheckBotActive();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckBotActive()
    {
        if (GameEnding || !BotOwner.gameObject.activeSelf) SetActive(false);
        else SetActive(true);
    }

    public void SetActive(bool active)
    {
        BotActive = active;
        if (active) return;
        BotOwner.Mover.Stop();
        PathCancellations++;
        AdsResets++;
        DuringCleanup?.Invoke();
    }
}
