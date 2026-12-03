using Orbit.Helpers;

int checks = 0;
void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
var gate = new RotationProbeWindow();
Check(gate.Get(null) == null && gate.Get("") == null, "missing identities do not consume capacity");
var a = gate.Get("a");
Check(ReferenceEquals(a, gate.Get("a")), "same actor retains throttle");
Check(gate.Sample(a, 0), "initial sample");
Check(!gate.Sample(a, 0.99f) && gate.Sample(a, 1), "one sample per second");
Check(gate.Report(a, 1, 1), "first report");
Check(!gate.Report(a, 15.99f, 2) && gate.Report(a, 16, 3), "15 second report interval");
var b = gate.Get("b"); var c = gate.Get("c");
Check(gate.Report(b, 16, 3), "second report in frame");
Check(!gate.Report(c, 16, 3), "frame budget enforced");
Check(gate.Report(c, 16.01f, 4), "budget deferral retains report eligibility");
Check(gate.Sample(b, 16.01f), "report does not consume rotation sample");
for (int i=0; i<125; i++) Check(gate.Get("bot"+i) != null, "bounded actor admitted");
Check(gate.Count == 128 && gate.Get("overflow") == null, "actor capacity bounded");
Check(!gate.Sample(null, 500) && !gate.Report(null, 500, 5), "overflow cannot report");
gate.Clear();
Check(gate.Count == 0 && gate.Sample(gate.Get("a"), 0) && gate.Report(gate.Get("a"), 0, 0), "raid cleanup resets clocks and capacity");
Console.WriteLine($"Rotation probe: {checks} checks passed.");
