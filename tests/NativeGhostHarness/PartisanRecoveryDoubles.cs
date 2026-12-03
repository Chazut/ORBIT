using EFT;
using UnityEngine;

public class AIMinePoint { public Vector3 Position; }
public class GroupPoint { public Vector3 Position; }
public class TestFirstAid
{
    public float _nextPosibleUseTime;
    public void FindDamagedPart() { }
    public bool HaveSmth2Use;
    public bool Have2Do, HaveWork, Using, IsBleeding;
    public EFT.InventoryLogic.Item CurUsingMeds;
    public int Refreshes;
    public Action OnRefresh;
    public void CheckParts() { Refreshes++; OnRefresh?.Invoke(); }
}
public class TestGoPoint { public Vector3 Point; public void SetPoint(Vector3 point) => Point=point; }
public class TestCovers
{
    public CustomNavigationPoint Point = new() { Position=new(15,0,0) };
    public CustomNavigationPoint GetClosestPoint(Vector3 pos, Func<GroupPoint,bool> predicate, bool printErrorLogsIfFail, int count) => Point;
}
