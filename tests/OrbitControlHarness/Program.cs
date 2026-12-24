using Orbit.Brain;

int checks = 0;
void Check(bool expected, bool dormant, bool combat, bool fire, float since, bool usingMeds, bool hands, string why)
{
    if (OrbitControlPolicy.CanTakeControl(dormant, combat, fire, since, usingMeds, hands) != expected)
        throw new Exception(why);
    checks++;
}
// Raid385, tyvas: FirstAid.Have2Do stayed true while Using was false.
// Reproduce the former 60-second gate and require recovery after the existing grace.
foreach (float seconds in new[] { 0.3f, 5.3f, 10.4f, 15.4f, 20.4f, 25.4f, 30.4f, 35.4f })
{
    bool legacy = !(true && seconds < 60f) && seconds >= 15f;
    if (legacy) throw new Exception("Evidence no longer reproduces old gate");
    Check(seconds >= 15f, false, false, false, seconds, false, false, "tyvas recorded recovery " + seconds);
}
foreach (float seconds in new[] { 0f, 14.99f, 15f, 59f, 60f, 120f, float.PositiveInfinity })
{
    Check(seconds >= 15f, false, false, false, seconds, false, false, "normal recovery boundary");
    Check(false, false, true, false, seconds, false, false, "SAIN combat protected");
    Check(false, false, false, true, seconds, false, false, "under fire protected");
    Check(false, false, false, false, seconds, true, false, "medical operation protected without timeout");
    Check(false, false, false, false, seconds, false, true, "medical hands during callback gap");
    Check(false, false, false, false, seconds, true, true, "medical controllers agree");
    Check(true, true, true, true, seconds, true, true, "dormant body stays under ORBIT");
}
Console.WriteLine($"PASS: {checks} control recovery checks, including raid385 and treatment beyond 60 seconds.");
var danger=new NativeDangerGrace();
if(danger.Blocks(1))throw new Exception("no fabricated danger");
for(int i=0;i<100;i++)
{
    danger.Observe(i*.2f);
    if(!danger.Blocks(i*.2f+.19f))throw new Exception("alternating AvoidDanger/idle must not restart ORBIT loot");
}
if(danger.Blocks(23)||danger.Blocks(0))throw new Exception("danger release/clock reset cannot permanently block ORBIT");
Console.WriteLine("PASS: 103 native danger quiet-window checks");
