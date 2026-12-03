namespace UnityEngine { public struct Vector2 { public static Vector2 zero=>new(); } }
namespace EFT {
 public class Player {
  public Movement MovementContext=new();public State CurrentManagedState=>MovementContext.OverridenState??MovementContext.NativeState;
  public int Stops;public void Move(UnityEngine.Vector2 input){Stops++;}public void UpdateInteractionCast(){}
 }
 public class Movement {
  public State OverridenState,NativeState,PickUpState,IdleState,MoveState;public Action PickupAction;public int Starts,Ends;
  public Movement(){NativeState=MoveState=new(this,false);IdleState=new(this,true);PickUpState=new(this,false);}
 }
 public class State(Movement movement,bool accepts) {
  public void Pickup(bool start,Action callback){
   if(ReferenceEquals(this,movement.OverridenState)){movement.Ends++;movement.OverridenState=null;return;}
   if(start&&accepts){movement.Starts++;movement.PickupAction=callback;movement.OverridenState=movement.PickUpState;}
  }
 }
}
