using PendingTests;
var power = new WorldObject();
var door = new Door { DoorState = EDoorState.Locked };
var def = new OperationDefinition { Power = power, Steps = new() {
    new() { Kind=OperationStepKind.Switch, Object=power, Position=new(0,0) },
    new() { Kind=OperationStepKind.Access, Object=door, Position=new(100,100) },
    new() { Kind=OperationStepKind.Loot, Object=door, Position=new(101,100) } } };
var plan = new OperationPlan(def, false);
var main = new MainObjective { Operation=plan, Position=new(0,0) }; plan.Main=main;
var running = new OperationPlan(def, false) { Active=true };
var squad = new Squad { Operation=running, MainObjectives=new() { main } };
var waypoints = new WaypointSystem();
int checks=0;
void Check(bool v,string message) { checks++; if (!v) throw new Exception(message); }
waypoints.TickOperation(squad,false);
Check(plan.Index==0, "pending switch not complete until Open");
power.DoorState=EDoorState.Open;
Check(waypoints.TickOperation(squad,false), "running operation keeps ownership");
Check(plan.Index==1 && main.Position==new Vec(100,100), "Rhyufer: pending ULTRA advances while 21WS stays active");
Check(!plan.Active && squad.Operation==running, "precondition update does not start another plan");
var revision=Orbit.Api.OrbitTelemetry.MainObjectivesRevision;
waypoints.TickOperation(squad,true);
Check(Orbit.Api.OrbitTelemetry.MainObjectivesRevision==revision, "unchanged state does not spam telemetry");
Check(plan.Index==1, "combat does not erase satisfied pending prerequisite");
power.DoorState=EDoorState.Shut;
waypoints.TickOperation(squad,false);
Check(plan.Index==0 && main.Position==new Vec(0,0), "expired shared power restores the prerequisite");
power.DoorState=EDoorState.Open; door.DoorState=EDoorState.Open; door.CurrentAngle=45;
waypoints.TickOperation(squad,false);
Check(plan.Index==1,"moving door is not considered fully open");
door.CurrentAngle=90;
waypoints.TickOperation(squad,false);
Check(plan.Index==2 && !main.Completed,"already-open access advances to loot without completing local work");
main.Completed=true; power.DoorState=EDoorState.Shut;
waypoints.TickOperation(squad,false);
Check(plan.Index==2,"completed objective stays completed after power expiration");
Check(running.Index==0,"pending synchronization never mutates the active plan");
Console.WriteLine($"PASS {checks} pending operation checks (production methods)");
