using Orbit.Entities;
using Orbit.Systems;
using Orbit.Navigation;
using EFT.Interactive;
using UnityEngine;

static class DoorFallbackTests
{
    internal static void Run(Action<bool,string> check)
    {
        var door = new Door(700);
        var locked = new Waypoint {Id=700,Position=new(20,0,0),LockedDoorsOnPath=new(){door}};
        var open = new Waypoint {Id=701,Position=new(30,0,0)};
        var squad = new Squad(); squad.FailedDoorUnlockIds.Add(700);
        var selector = new WaypointSystem {Detour=false};
        selector._cells[0,0].Waypoints.AddRange(new[]{locked,open});
        Log.Lines.Clear();
        for(var i=0;i<200;i++)
        {
            Time.time=i*.5f;
            check(selector.Assign(squad)==open,"raid156: actual fallback must select the usable alternative, not return a refused pick to assignment");
        }
        check(!Log.Lines.Any(l=>l.Contains("previously refused")),"selection does not feed the refusal/rejection loop");
        selector._cells[0,0].Waypoints.Remove(open);
        check(selector.Select(squad)==null,"all-refused cell has no fallback candidate");
        door.DoorState=EDoorState.Open;
        check(selector.Assign(squad)==locked,"world unlock restores the item without a reroll or permanent blacklist");
        door.DoorState=EDoorState.Locked;
        var another=new Squad();another.Personality.LockedDoorUnlockProba=1;
        check(selector.Assign(another)==locked,"another squad can still grant the same door");

        {
            Time.time=0;
            var member=new Agent();var team=new Squad{Main=true};team.Members.Add(member);
            var refused=new Waypoint{Id=43248,Position=new(2,0,0)};
            var alternate=new Waypoint{Id=1159,Category=WaypointCategory.Synthetic,Position=new(3,0,0)};
            var picker=new WaypointSystem();picker._cells[0,0].Waypoints.AddRange(new[]{refused,alternate});
            member.AccessRejectedPoiIds.Reject(refused.Id,member.Position,Time.time);
            for(int tick=0;tick<100;tick++){Time.time=tick*.1f;check(picker.Select(team)==alternate,"raid396 shared priority honors temporary member access refusal");}
            check(!team.CompletedPoiIds.Contains(refused.Id)&&!member.ValueSkippedPoiIds.Contains(refused.Id),"access failure never marks loot consumed or valueless");
            Time.time=15.1f;check(picker.Select(team)==refused,"temporary exclusion expires");
            member.AccessRejectedPoiIds.Reject(refused.Id,member.Position,Time.time);member.Position=new(6,0,0);
            check(picker.Select(team)==alternate,"moving cannot retry the failed target in the same tick");
            Time.time += 3.1f;
            check(picker.Select(team)==refused,"different physical approach reopens target after the minimum retry delay");
            member.AccessRejectedPoiIds.Reject(refused.Id,member.Position,Time.time);team.Members.Add(new Agent());
            check(picker.Select(team)==refused,"another capable member may still search");
        }
        {
            var exit=new Waypoint{Id=8,Category=WaypointCategory.Exfil};var quest=new Waypoint{Id=9,Category=WaypointCategory.Quest};
            var team=new Squad{Main=true};var picker=new WaypointSystem();picker._cells[0,0].Waypoints.AddRange(new[]{exit,quest});
            check(picker.Select(team)==quest,"raid395 nearby exit cannot override quest without extraction request");
            team.ExtractRequested=true;check(picker.Select(team)==quest,"unselected exit cannot become main anchor");
            team.NearestExfilCached=exit;check(picker.Select(team)==exit,"requested eligible exit remains usable");
        }
    }
}
