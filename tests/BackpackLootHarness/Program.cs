using EFT.Interactive;
using EFT.InventoryLogic;
using Orbit.Looting;

MedicalReserveTests.Run(Check);

static void Check(bool result, string message)
{
    if (!result) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static (InventoryController IC, Grid Bag, Grid Pouch, Item Source, Grid World, OrbitLootHandler Bot) SetUp(int w, int h)
{
    var ic = new InventoryController();
    Grid Equip(EquipmentSlot key,int width,int height)
    {
        var bag = new CompoundItem();
        var slot = new Slot { ParentItem = ic.Equipment, ContainedItem = bag };
        ic.Equipment.Slots[key]=slot;
        bag.CurrentAddress = new ItemAddress(slot);
        var grid = new Grid { ParentItem=bag, Owner=ic, GridWidth=width, GridHeight=height };
        bag.Grids=[grid];
        return grid;
    }
    var pouch = Equip(EquipmentSlot.SecuredContainer,4,4);
    var bag = Equip(EquipmentSlot.Backpack,w,h);
    var painting = new Item {Name="Mona Lisa Replica",W=3,H=4,Price=4_500_000};
    var world = new Grid {ParentItem=new CompoundItem(),GridWidth=4,GridHeight=4};
    world.Put(painting,new(0,0,ItemRotation.Horizontal));
    var bot = new OrbitLootHandler {CurrentTargetKind=LootKind.Item,CurrentTarget=new LootItem {Item=painting}};
    bot._player.InventoryController = ic;
    return (ic,bag,pouch,painting,world,bot);
}
static Item Put(Grid bag,int x,int y,float value=1000)
{
    var item = new Item {Price=value};
    bag.Put(item,new(x,y,ItemRotation.Horizontal));
    return item;
}

var empty = SetUp(3,4);
var direct = await empty.Bot.Prepare(empty.Source,empty.IC);
Check(direct.Succeeded && ((MoveResult)direct.Value).To.Container == empty.Bag, "secure preferred by native pickup, safe bag used instead");
var inside = Put(empty.Pouch,0,0);
Check(RaidLootPlacement.GoesIntoSecureSlot(new MergeResult(inside),empty.IC)
    && RaidLootPlacement.GoesIntoSecureSlot(new TransferResult(inside),empty.IC), "stack merges and partial transfers into secure storage rejected");
var innerBag = new CompoundItem();
empty.Pouch.Put(innerBag,new(1,0,ItemRotation.Horizontal));
var inner = new Grid { ParentItem=innerBag };
Check(RaidLootPlacement.InSecureSlot(inner,empty.IC) && RaidLootPlacement.GoesIntoSecureSlot(new SwapResult(direct.Value is MoveResult m ? m.To : null,new ItemAddress(inner)),empty.IC), "nested grids and reverse swap destination protected");

var fragmented = SetUp(4,4);
for (int row=0;row<4;row++) Put(fragmented.Bag,row,row);
var planned = await fragmented.Bot.Prepare(fragmented.Source,fragmented.IC);
Check(planned.Succeeded && fragmented.IC.Dropped.Count == 0 && fragmented.Bag.Items.Count == 4, "3x4 painting fits fragmented 4x4 bag after moving residents");
Check((await fragmented.IC.TryRunNetworkTransaction(planned,null)).Succeed && fragmented.Source.CurrentAddress.Container == fragmented.Bag, "planned pickup really fits after rearrangement");

var full = SetUp(4,4);
for(int y=0;y<4;y++) for(int x=0;x<4;x++) Put(full.Bag,x,y,x==0?2_000_000:1000);
full.Bot.CurrentTargetKind=LootKind.Container;
full.Bot._currentSourceRoot=full.World.ParentItem;
var clock = System.Diagnostics.Stopwatch.StartNew();
var dropTimes = new List<long>();
full.IC.AfterThrow = () => dropTimes.Add(clock.ElapsedMilliseconds);
var replacement = full.Bot.Prepare(full.Source,full.IC);
Check(dropTimes.Count == 1 && !replacement.IsCompleted, "first drop is immediate and the next drop yields");
var exchange = await replacement;
var delays = UnityEngine.Random.Delays;
Check(delays.Count == dropTimes.Count - 1 && delays.Distinct().Count() == 2
    && delays.Select((ms, i) => dropTimes[i + 1] - dropTimes[i] >= ms - 20).All(ok => ok),
    "twelve confirmed drops have eleven variable gaps and no wait after the last");
Check(exchange.Succeeded && full.IC.Dropped.Count == 12 && full.IC.Dropped.Sum(i=>i.Price)==12000 && full.Bag.Items.Count == 4, "full container pickup displaces cheapest profitable rectangle only");
Check(full.Bot.Stats.TotalGained == -12000 && full.IC.Dropped.TrueForAll(i=>i.CurrentAddress==null), "drops confirmed, deducted, and available outside the bag");
var expensive = SetUp(3,4);
var stack = Put(expensive.Bag,0,0,500_000); stack.StackObjectsCount=9;
var rejected = await expensive.Bot.Prepare(expensive.Source,expensive.IC);
Check(!rejected.Succeeded && expensive.IC.Dropped.Count==0 && expensive.Bag.Items.Contains(stack), "equal stack value kept and secure slot unused");

var nested = SetUp(3,4);
var caseItem = new CompoundItem {Price=100};
nested.Bag.Put(caseItem,new(0,0,ItemRotation.Horizontal));
var caseGrid = new Grid { ParentItem=caseItem }; caseItem.Grids=[caseGrid];
Put(caseGrid,0,0,5_000_000);
Check(!(await nested.Bot.Prepare(nested.Source,nested.IC)).Succeeded && nested.IC.Dropped.Count==0, "full contents of a cheap case count toward replacement cost");
foreach (var essential in new Item[] { new Meds(), new ThrowWeap(), new Item { Component=new KeyComponent() },
    new Item { Component=new DogtagComponent() }, new Magazine { Family="sidearm" }, new Ammo { Caliber="9mm" } })
{
    var loadout = SetUp(3,4);
    loadout.IC.Equipment.Slots[EquipmentSlot.Holster] = new Slot { ContainedItem = new Weapon {
        AmmoCaliber="9mm", MagazineSlot = new Slot { Family="sidearm" } } };
    loadout.Bag.Put(essential,new(0,0,ItemRotation.Horizontal));
    Check(!(await loadout.Bot.Prepare(loadout.Source,loadout.IC)).Succeeded && loadout.IC.Dropped.Count == 0,
        $"kept {essential.GetType().Name} over the painting, including holster reserves");
}
var protectedCase = SetUp(3,4);
var cheapCase = new CompoundItem();
protectedCase.Bag.Put(cheapCase,new(0,0,ItemRotation.Horizontal));
var pocket = new Grid { ParentItem=cheapCase };
cheapCase.Grids=[pocket];
pocket.Put(new Meds(),new(0,0,ItemRotation.Horizontal));
Check(!(await protectedCase.Bot.Prepare(protectedCase.Source,protectedCase.IC)).Succeeded && protectedCase.IC.Dropped.Count==0,
    "meds inside a cheap container protect the whole container");
var changed = SetUp(3,4);
Put(changed.Bag,0,0);
var spare = new Magazine { Family="new gun" };
changed.Bag.Put(spare,new(1,0,ItemRotation.Horizontal));
changed.IC.AfterThrow = () => changed.IC.Equipment.Slots[EquipmentSlot.SecondPrimaryWeapon] = new Slot {
    ContainedItem = new Weapon { MagazineSlot = new Slot { Family="new gun" } } };
Check(!(await changed.Bot.Prepare(changed.Source,changed.IC)).Succeeded && changed.IC.Dropped.Count==1
    && changed.Bag.Items.Contains(spare), "newly compatible magazine protected between two real drops");
var foreignMag = SetUp(3,4);
foreignMag.Bag.Put(new Magazine { Family="unused" },new(0,0,ItemRotation.Horizontal));
Check((await foreignMag.Bot.Prepare(foreignMag.Source,foreignMag.IC)).Succeeded && foreignMag.IC.Dropped.Count==1,
    "incompatible spare can still make room for better loot");
var ghost = SetUp(3,4);
var resident=Put(ghost.Bag,0,0);
ghost.IC.ForbiddenDrop=resident;
Check(!(await ghost.Bot.Prepare(ghost.Source,ghost.IC)).Succeeded && ghost.IC.Dropped.Count==0,"discard limits protect resident");
ghost.IC.ForbiddenDrop=null; ghost.Bot.DormantMode=true;
try { await ghost.Bot.Prepare(ghost.Source,ghost.IC); throw new Exception("expected wake"); }
catch (LootInventoryBusyException) {}
Check(ghost.Bot.NeedsAwakeInventory && ghost.IC.Dropped.Count==0,"ghost requests a wake before physical drop");
ghost.Bot.DormantMode=false; ghost.IC.Reject=ghost.Source;
Check(!(await ghost.Bot.Prepare(ghost.Source,ghost.IC)).Succeeded && ghost.IC.Dropped.Count==0 && resident.CurrentAddress.Container==ghost.Bag,"failed native pickup preflight rolls back grid before any drop");
ghost.IC.Reject=null; resident.PinLockState=EItemPinLockState.Locked;
Check(!(await ghost.Bot.Prepare(ghost.Source,ghost.IC)).Succeeded && ghost.IC.Dropped.Count==0,"pinned item retained");
var small=SetUp(2,4);
Check(!(await small.Bot.Prepare(small.Source,small.IC)).Succeeded && small.Pouch.Items.Count==0,"too narrow in both orientations: leave the painting at source");
var split = SetUp(2,4);
var splitBag = (CompoundItem)split.Bag.ParentItem;
splitBag.Grids=[split.Bag,new Grid {ParentItem=splitBag,Owner=split.IC,GridWidth=2,GridHeight=4}];
Check(!(await split.Bot.Prepare(split.Source,split.IC)).Succeeded,"sixteen free cells in two narrow compartments cannot fit one painting");
var sort = SetUp(4,5);
var a=Put(sort.Bag,1,0); a.W=a.H=2;
var b=Put(sort.Bag,1,2); b.W=b.H=2;
void Layout(int ax,int ay,int bx,int by)
{
    sort.Bag.Remove(a,false); sort.Bag.Remove(b,false);
    sort.Bag.Put(a,new(ax,ay,ItemRotation.Horizontal)); sort.Bag.Put(b,new(bx,by,ItemRotation.Horizontal));
}
int sorts=0;
sort.IC.Sort=()=>{
    Layout(0,0,2,0);
    return new SortResult(()=>Layout(1,0,1,2),()=>{ sorts++; Layout(0,0,2,0); });
};
Check((await sort.Bot.Prepare(sort.Source,sort.IC)).Succeeded && sorts==1 && sort.IC.Dropped.Count==0,
    "full native sort packs two crates together before sacrificing anything");
var rotated=SetUp(4,3);
Check((await rotated.Bot.Prepare(rotated.Source,rotated.IC)).Succeeded,"rotated painting fits");
var lost=SetUp(3,4);
Put(lost.Bag,0,0); Put(lost.Bag,1,0);
lost.IC.AfterThrow=()=>lost.World.Remove(lost.Source,false);
Check(!(await lost.Bot.Prepare(lost.Source,lost.IC)).Succeeded && lost.IC.Dropped.Count==1,"source taken during a network operation stops further drops");
var canceled=SetUp(3,4);
Put(canceled.Bag,0,0); Put(canceled.Bag,1,0);
using var cancel=new CancellationTokenSource();
canceled.IC.AfterThrow=()=>cancel.Cancel();
try { await canceled.Bot.Prepare(canceled.Source,canceled.IC,cancel.Token); throw new Exception("expected cancellation"); }
catch(OperationCanceledException){}
Check(canceled.IC.Dropped.Count==1 && canceled.Pouch.Items.Count==0,"cancelled loot session stops after the in-flight drop");

static async Task ExpectCancelled(Task sorting)
{
    try { await sorting; }
    catch (OperationCanceledException) { return; }
    throw new Exception("expected interrupted sort");
}

foreach (bool underFire in new[] { false, true })
{
    var contact = SetUp(3,4);
    Put(contact.Bag,0,0); Put(contact.Bag,1,0);
    var sorting = contact.Bot.Prepare(contact.Source,contact.IC);
    // Threat arrives in the gap, before the action layer has cancelled the token.
    contact.Bot._bot.Memory.HaveEnemy = !underFire;
    contact.Bot._bot.Memory.IsUnderFire = underFire;
    await ExpectCancelled(sorting);
    Check(contact.IC.Dropped.Count == 1 && contact.Bot.Stats.TotalGained == -1000
        && contact.Bag.Items.Count == 1 && contact.World.Items.Contains(contact.Source),
        "enemy or incoming fire during the pause preserves remaining cargo and leaves the target at source");
    contact.Bot._bot.Memory.HaveEnemy = contact.Bot._bot.Memory.IsUnderFire = false;
    Check((await contact.Bot.Prepare(contact.Source,contact.IC)).Succeeded && contact.IC.Dropped.Count == 2,
        "a fresh session after combat replans from the actual inventory");
}

var blocked = SetUp(3,4);
Put(blocked.Bag,0,0);
blocked.Bot._bot.Memory.IsUnderFire = true;
await ExpectCancelled(blocked.Bot.Prepare(blocked.Source,blocked.IC));
Check(blocked.IC.Dropped.Count == 0, "combat before the first drop keeps the whole bag");

var gap = SetUp(3,4);
Put(gap.Bag,0,0); Put(gap.Bag,1,0);
using var gapCancel = new CancellationTokenSource();
var waiting = gap.Bot.Prepare(gap.Source,gap.IC,gapCancel.Token);
gapCancel.Cancel();
await ExpectCancelled(waiting);
Check(gap.IC.Dropped.Count == 1 && gap.World.Items.Contains(gap.Source), "action handoff cancels a pending gap");

foreach (var late in new[] { "accepted", "refused", "retired" })
{
    var inFlight = SetUp(3,4);
    Put(inFlight.Bag,0,0); Put(inFlight.Bag,1,0);
    Action<bool> reply = null;
    inFlight.IC.SubmitThrow = callback => reply = callback;
    using var handoff = new CancellationTokenSource();
    var sorting = inFlight.Bot.Prepare(inFlight.Source,inFlight.IC,handoff.Token);
    var transaction = LootActorGuard.LastTransaction;
    handoff.Cancel();
    await ExpectCancelled(sorting);
    Check(reply != null && !transaction.IsCompleted && inFlight.Bot.Stats.TotalGained == 0,
        "combat hands back control before the pending throw is acknowledged");
    inFlight.Bot.HasLiveOwner = late != "retired";
    reply(late != "refused");
    await transaction;
    Check(inFlight.IC.Dropped.Count == (late == "refused" ? 0 : 1)
        && inFlight.Bot.Stats.TotalGained == (late == "accepted" ? -1000 : 0)
        && inFlight.World.Items.Contains(inFlight.Source), "late " + late + " reply cannot resume sorting");
}

var freed = SetUp(3,4);
Put(freed.Bag,0,0); Put(freed.Bag,1,0);
var recheck = freed.Bot.Prepare(freed.Source,freed.IC);
var extraGrid = new Grid { ParentItem=freed.Bag.ParentItem, Owner=freed.IC, GridWidth=3, GridHeight=4 };
((CompoundItem)freed.Bag.ParentItem).Grids = [freed.Bag, extraGrid];
Check((await recheck).Succeeded && freed.IC.Dropped.Count == 1, "new space during the pause avoids another drop");

// Interchange. A weapon change can acquire the inventory between reveal and pickup.
static (OrbitLootHandler Handler, InventoryController IC, Item Source, Grid Bag) Corpse()
{
    var c = SetUp(4,4);
    c.Bot.CurrentTargetKind = LootKind.Corpse;
    c.Bot._currentSourceRoot = c.World.ParentItem;
    return (c.Bot, c.IC, c.Source, c.Bag);
}
var pickup = Corpse();
pickup.IC.ActiveEvents.Add(null);
Check(pickup.Handler.Ready(pickup.Source).IsCompletedSuccessfully, "idle corpse pickup never yields");
pickup.IC.Blocked = true;
int polls = 0;
pickup.Handler.Checkpoint = () =>
{
    pickup.IC.Blocked = false;
    if (++polls == 1)
    {
        pickup.IC.ActiveEvents.Add(new ItemEventArgs());
        Put(pickup.Bag,0,0);
    }
    else pickup.IC.ActiveEvents.Clear();
};
Check(await pickup.Handler.Ready(pickup.Source) && polls == 2 && !pickup.Handler.Retryable,
    "same corpse entry waits for both the lock and the following item event");
pickup.Handler.Checkpoint = null;
var move = await pickup.Handler.Prepare(pickup.Source, pickup.IC);
Check(move.Succeeded && (await pickup.IC.TryRunNetworkTransaction(move,null)).Succeed
    && pickup.Bag.Items.Count == 2 && pickup.Bag.Items.Contains(pickup.Source),
    "pickup uses current free space after the wait");

var rig = Corpse();
rig.IC.ActiveEvents.Add(new ItemEventArgs());
rig.Handler.Checkpoint = rig.IC.ActiveEvents.Clear;
Check(await rig.Handler.Ready(rig.Source, rig:true) && !rig.Handler.Retryable,
    "a transient event clears before starting a rig transfer");
rig.IC.Blocked = true;
rig.Handler.Checkpoint = () => UnityEngine.Time.realtimeSinceStartup += 3;
Check(!await rig.Handler.Ready(rig.Source, rig:true) && !rig.Handler.Retryable && rig.Bag.Items.Count == 0,
    "persistent lock skips the optional rig upgrade before any carry moves");
try { await rig.Handler.Ready(rig.Source); throw new Exception("expected inventory retry"); }
catch (LootInventoryBusyException busy) { Check(busy.Message == "inventory-blocked", "required pickup retains bounded retry on timeout"); }
rig.Handler.DormantMode = true;
rig.IC.Blocked = false;
rig.IC.ActiveEvents.Add(new ItemEventArgs());
Check(rig.Handler.Ready(rig.Source).IsCompletedSuccessfully, "dormant looting never waits for active hands");
try { rig.Handler.CheckInventoryForSession(default); throw new Exception("expected wake request"); }
catch (LootInventoryBusyException busy)
{
    Check(busy.Message == "active-item-event" && rig.Handler.NeedsAwakeInventory && rig.Handler.Retryable,
        "transaction guard still requests wake and retry for a dormant event");
}

var taken = Corpse();
taken.IC.Blocked = true;
taken.Handler.Checkpoint = () => taken.Source.CurrentAddress = null;
Check(!await taken.Handler.Ready(taken.Source) && !taken.Handler.Retryable,
    "a missing item is skipped without repeating the search");
var moved = Corpse();
moved.IC.Blocked = true;
moved.Handler.Checkpoint = () =>
{
    moved.IC.Blocked = false;
    moved.Handler._currentSourceRoot = new CompoundItem();
};
Check(!await moved.Handler.Ready(moved.Source, rig:true), "a rig no longer on the corpse cannot enter the transfer");
using (var token = new CancellationTokenSource())
{
    var pending = Corpse();
    pending.IC.Blocked = true;
    var wait = pending.Handler.Ready(pending.Source, ct:token.Token);
    token.Cancel();
    await ExpectCancelled(wait.AsTask());
    Check(!pending.Handler.Retryable, "canceling an inventory wait never schedules an inventory retry");
}
foreach (string cause in new[] { "combat", "layer", "session", "inventory", "target" })
{
    var c = Corpse();
    c.IC.Blocked = true;
    c.Handler.Checkpoint = () =>
    {
        c.IC.Blocked = false;
        switch (cause)
        {
            case "combat": c.Handler._bot.Memory.HaveEnemy = true; break;
            case "layer": c.Handler._bot.Owned = false; break;
            case "session": c.Handler.HasLiveOwner = false; break;
            case "inventory": c.Handler._player.InventoryController = new InventoryController(); break;
            case "target": c.Handler.CurrentTarget = new LootItem(); break;
        }
    };
    await ExpectCancelled(c.Handler.Ready(c.Source).AsTask());
    Check(!c.Handler.Retryable && c.Bag.Items.Count == 0, "inventory wait yields on change of " + cause);
}
