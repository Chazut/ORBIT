using EFT.Interactive;using UnityEngine;using System.Reflection;namespace Orbit.Systems;
internal class CatalogFixture {
 readonly MultiStepCatalog catalog=new("none",new());
 internal OperationStep Warehouse(WorldInteractiveObject o)=>Step(o,new(352.395f,1.231f,-39.127f));
 internal OperationStep Hermetic(WorldInteractiveObject o)=>Step(o,new(-60.083f,-7.042f,76.826f));
 internal OperationStep D2(WorldInteractiveObject o)=>Step(o,new(-116.3f,-18.4f,169.3f));
 OperationStep Step(WorldInteractiveObject o,Vector3 point){
 ((Dictionary<string,WorldInteractiveObject>)typeof(MultiStepCatalog).GetField("_objects",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(catalog))[o.Id]=o;
 return (OperationStep)typeof(MultiStepCatalog).GetMethod("Step",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(catalog,[o.Id,o.Id,false,(Vector3?)point,false]); }
}
