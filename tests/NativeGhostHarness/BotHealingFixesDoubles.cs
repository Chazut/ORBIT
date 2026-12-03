using Comfort.Common;

namespace Comfort.Common
{
    public class Result<T> { public bool Succeed; public T Value; public string Error; }
}
namespace EFT
{
    public partial class Health
    {
        public bool AllowMedicine = true;
        public bool CanApplyItem(InventoryLogic.Item item, EBodyPart part) => AllowMedicine;
    }
    public interface IQuickUseItem { }
    public interface IMedsController { void SetOnUsedCallback(Action<Result<IQuickUseItem>> callback); }
    public partial class Player
    {
        public int MedicineHandsCalls;
        public bool CompleteMedicineHands = true;
        public Action<Result<IMedsController>> MedicineHandsCallback;
        public MedsController MedicineController = new();
        public void SetInHands(InventoryLogic.Item item, EBodyPart part, int variant, Action<Result<IMedsController>> callback)
        {
            MedicineHandsCalls++;
            MedicineHandsCallback = callback;
            if (CompleteMedicineHands) callback(new() { Succeed = true, Value = MedicineController });
        }
        public class MedsController : IMedsController
        {
            public bool _failedToApply, CompleteUse = true;
            public Action<Result<IQuickUseItem>> UsedCallback;
            public void SetOnUsedCallback(Action<Result<IQuickUseItem>> callback)
            {
                UsedCallback = callback;
                if (CompleteUse) callback(new() { Succeed = true });
            }
        }
    }
}
namespace EFT.HealthSystem
{
    public interface IBleeding { }
    public interface ILightBleeding : IBleeding { }
    public interface IHeavyBleeding : IBleeding { }
    public interface IHealthController { T FindActiveEffect<T>(EBodyPart part); }
}
namespace EFT.InventoryLogic
{
    public enum EDamageEffectType { LightBleeding, HeavyBleeding }
    public class HealthEffectsComponent
    {
        public class Effect { public float Cost; }
        public Dictionary<EDamageEffectType, Effect> DamageEffects = new();
    }
}
