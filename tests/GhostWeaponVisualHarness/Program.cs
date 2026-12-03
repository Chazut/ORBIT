using EFT;using UnityEngine;using Orbit.Systems;using Orbit.Helpers;
int checks=0;void Check(bool b,string s){checks++;if(!b)throw new Exception(s);}
(Player,GameObject,Renderer,Light) Setup(string name){var p=new Player{ProfileId=name};DormancySystem.Sleeping.Add(name);var g=new GameObject();g.Add<WeaponPrefab>();p.HandsController.ControllerGameObject=g;return(p,g,g.Add<Renderer>(),g.Add<Light>());}
var(a,root,r,l)=Setup("a");var alreadyOff=root.Add<Renderer>();alreadyOff.forceRenderingOff=true;var disabled=root.Add<Light>();disabled.enabled=false;
GhostWeaponVisuals.Sleep(a);Check(r.forceRenderingOff&&!l.enabled,"held weapon and light masked");Check(r.enabled,"normal renderer enabled state unchanged");
GhostWeaponVisuals.Sleep(a);GhostWeaponVisuals.Wake(a);Check(!r.forceRenderingOff&&l.enabled,"repeat hide does not overwrite original states");Check(!alreadyOff.forceRenderingOff,"wake releases a previously captured culling mask");
Check(!disabled.enabled,"a light switched off before sleep stays off after wake");
alreadyOff.forceRenderingOff=true;
GhostWeaponVisuals.Sleep(a);var newRenderer=root.Add<Renderer>();var newLight=root.Add<Light>();Time.time=3;GhostWeaponVisuals.Tick();Check(newRenderer.forceRenderingOff&&!newLight.enabled,"late attachments masked by cached periodic scan");
GhostWeaponVisuals.Release(root);Check(!r.forceRenderingOff&&!newRenderer.forceRenderingOff&&newLight.enabled,"pool return restores all owned visuals");
Check(alreadyOff.forceRenderingOff&&!disabled.enabled,"pool return preserves pre-existing renderer and light states");
var(b,other,br,bl)=Setup("b");b.HandsController.ControllerGameObject=root;GhostWeaponVisuals.Hide(b,root);GhostWeaponVisuals.Wake(a);Check(r.forceRenderingOff,"old owner wake cannot release new owner's pooled firearm");GhostWeaponVisuals.Wake(b);Check(!r.forceRenderingOff,"new owner restores reused weapon");
GhostWeaponVisuals.Sleep(a);var incoming=new GameObject();incoming.Add<WeaponPrefab>();var ir=incoming.Add<Renderer>();GhostWeaponVisuals.Hide(a,incoming);GhostWeaponVisuals.Tick();GhostWeaponVisuals.Tick();Check(r.forceRenderingOff&&ir.forceRenderingOff,"asynchronous Parent masks old and incoming weapons before hands assignment");a.HandsController.ControllerGameObject=incoming;GhostWeaponVisuals.Release(root);Check(!r.forceRenderingOff&&ir.forceRenderingOff,"old weapon pooling preserves incoming mask");
GhostWeaponVisuals.Wake(a);Check(!ir.forceRenderingOff,"wake restores incoming weapon");GhostWeaponVisuals.Sleep(a);a.HealthController.IsAlive=false;GhostWeaponVisuals.Tick();Check(!ir.forceRenderingOff,"death fallback restores corpse visuals");
a.HealthController.IsAlive=true;GhostWeaponVisuals.Sleep(a);DormancySystem.Sleeping.Remove("a");GhostWeaponVisuals.Tick();Check(!ir.forceRenderingOff,"lost dormancy restores visibility");
DormancySystem.Sleeping.Add("a");GhostWeaponVisuals.Sleep(a);GhostWeaponVisuals.Sleep(b);GhostWeaponVisuals.Clear();Check(!ir.forceRenderingOff&&!r.forceRenderingOff,"raid cleanup restores all leases");
Check(PerformanceJournal.Events.Count<40,"bounded transition diagnostics, no per-frame event spam");Console.WriteLine($"PASS {checks} Ghost weapon lifecycle checks");
