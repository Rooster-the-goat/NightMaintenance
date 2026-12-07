using System.IO;
using UnityEngine;

namespace NightMaintenance
{
    public partial class NMGame
    {
        const float KO_TIME = 18f, INV_TIME = 4f;

        // ---- one step of the night (host only) ----
        void SimStep(float dt)
        {
            var N = NIGHTS[night];
            float harder = Coop ? 1.2f : 1f;   // co-op is about 20% harder

            for (int i = 0; i < MAXP; i++) if (players[i].active) ApplyActions(i);
            RolesStep(dt);   // the kitchen, the peekers, the broken animatronic (NMRush.cs)

            clock += dt;
            if (clock >= 6 * N.hour)
            {
                if (AllJobsDone()) { Win(); return; }
                if (!overtime) { overtime = true; Announce("6 AM... but the checklist isn't done. OVERTIME!"); }
                clock = 6 * N.hour;
            }

            // power (the battery): closed doors, open cameras and the tools drain it; at zero the lights and the camera
            // flash die, but the doors and the cameras still work. SECURITY plugs in batteries (NMSupplies.cs)
            bool cams = seatedBy >= 0 && players[seatedBy].camsOpen;
            if (power > 0)
            {
                // a junker at the generator doubles the whole drain (capped at x2)
                power -= dt * harder * N.drain * DrainMul * PowerSaveMul * FaultDrainMul * (0.09f + ((doorL ? 0.3f : 0) + (doorR ? 0.3f : 0) + (blind ? BLIND_DRAIN : 0) + (ventDoor ? 0.25f : 0)) * DoorDrainMul + (cams ? 0.15f : 0));
                if (power <= 0 && Supplied(0)) { supplyNow &= unchecked((byte)~1); power = 20f; Announce("The spare battery kicks in · 20% power"); }
                else if (power <= 0) { power = 0; Announce("The power is out! No lights, no camera flash · SECURITY: plug in a battery (B)"); }
            }
            FaultsStep(dt); FaultEffects();   // things break (NMFaults.cs)
            lureCD = Mathf.Max(0, lureCD - dt); flickCD = Mathf.Max(0, flickCD - dt); flickT = Mathf.Max(0, flickT - dt); flashCD = Mathf.Max(0, flashCD - dt);
            if (flickT <= 0) flickRoom = -1;

            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                if (!p.active) continue;
                p.inv = Mathf.Max(0, p.inv - dt);
                if (p.ko > 0)
                {
                    p.ko -= dt;
                    if (p.ko <= 0) { p.ko = 0; p.inv = INV_TIME; p.spawnPos = WakePoint() + new Vector3(i * 0.6f - 0.9f, 0.05f, 0); p.spawnN++; p.pos = p.spawnPos; }
                }
                p.noise = Mathf.Max(p.noise, WorkNoise(i));
            }

            JobsStep(dt);
            StationsHost();
            if (!devNoBots) { BotsUpdate(dt); JunkersUpdate(dt); VentsUpdate(dt); }   // dev menu god mode
            if (result != 0) return;

            // everyone down at once = the night is over
            bool anyUp = false;
            for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko <= 0) anyUp = true;
            if (ActivePlayers() > 0 && !anyUp) { result = 2; phase = Phase.End; }
        }

        void Win()
        {
            result = 1; phase = Phase.End;
            SaveWin(night);
        }

        void ApplyActions(int i)
        {
            var p = players[i];
            if (p.cSeat != p.aSeat)
            {
                p.aSeat = p.cSeat;
                if (seatedBy < 0 && p.ko <= 0 && MayRole(i, R_SECURITY) && (chairPos - p.pos).magnitude < 2.4f) seatedBy = i;   // SECURITY's chair (NMRush.cs)
            }
            if (p.cStand != p.aStand) { p.aStand = p.cStand; if (seatedBy == i) { seatedBy = -1; p.camsOpen = false; } }
            if (p.cDoorL != p.aDoorL) { p.aDoorL = p.cDoorL; if (CanUseDoor(i, true)) doorL = !doorL; }
            if (p.cDoorR != p.aDoorR) { p.aDoorR = p.cDoorR; if (CanUseDoor(i, false)) doorR = !doorR; }
            if (p.cBlind != p.aBlind) { p.aBlind = p.cBlind; if (CanUseBlind(i)) blind = !blind; }
            if (p.cMistake != p.aMistake) { p.aMistake = p.cMistake; StationMistake(i); }
            if (p.cMgDone != p.aMgDone) { p.aMgDone = p.cMgDone; HostStationDone(i, p.mgDoneUid, p.mgScore); }
            if (p.cAct != p.aAct) { p.aAct = p.cAct; if (p.ko <= 0) HostJobAction(i, p.actJob, p.actStep); }
            if (p.cPing != p.aPing) { p.aPing = p.cPing; pings.RemoveAll(x => x.slot == i); pings.Add(new Ping { pos = p.pingPos, slot = i, t = 6f }); }
            if (p.cTool != p.aTool)
            {
                p.aTool = p.cTool;
                if (p.toolKind == TOOL_TV) { if (p.ko <= 0 && p.toolRoom >= 0 && p.toolRoom < CamCount) tvCam = p.toolRoom; }   // the office TV (anyone in the office)
                else if (seatedBy == i && p.camsOpen)
                {
                    if (p.toolKind == 1) Lure(p.toolRoom);
                    else if (p.toolKind == 2) Flick(p.toolRoom);
                    else if (p.toolKind == 3 && p.toolRoom >= 0 && p.toolRoom < rooms.Count) { pings.RemoveAll(x => x.slot == i); pings.Add(new Ping { pos = rooms[p.toolRoom].center, slot = i, t = 6f }); }
                    else if (p.toolKind == 4) CamFlash(p.toolRoom);
                }
                else if (p.toolKind >= TOOL_KIND_BASE) UseTaskTool(i, (TaskTool)(p.toolKind - TOOL_KIND_BASE));
            }
            if (p.cFuse != p.aFuse) { p.aFuse = p.cFuse; if (p.ko <= 0) HostFuse(i, p.actJob); }   // a spare fuse (NMFaults.cs)
            HostShopActions(i);   // the time clock, the shop computer, votes (NMShop.cs)
            HostDogActions(i);    // petting the dog, its look (NMDog.cs)
            HostVentActions(i);   // the vent door, sealing the vent (NMVents.cs)
        }

        bool CanUseDoor(int i, bool left)
        {
            var p = players[i];
            if (p.ko > 0) return false;
            var door = OfficeDoorPos(left);
            bool InDoorway(Vector3 q) => Mathf.Abs(q.x - door.x) < 0.45f && Mathf.Abs(q.z - door.z) < 0.8f;
            for (int k = 0; k < MAXP; k++) if (players[k].active && !players[k].hidden && seatedBy != k && InDoorway(players[k].pos)) return false;   // it won't close on a guard
            if (seatedBy == i) return true;
            return (door - p.pos).magnitude < 2.6f;
        }

        void KnockOut(int i, BotState b)
        {
            var p = players[i];
            if (p.ko > 0 || devNoBots) return;
            p.ko = KO_TIME;
 p.work = -1; p.camsOpen = false;
            if (seatedBy == i) seatedBy = -1;
            JobsOnKO(i);
            foreach (var o in bots) if (o.st == "chase" && o.tk == i) { o.st = "search"; o.t = 2f; o.going = false; if (o.ag != null && o.ag.isOnNavMesh) o.ag.ResetPath(); }
            b.offCD = Mathf.Min(b.offCD, 6f); Patrol(b);
            Announce((p.name.Length > 0 ? p.name : "A guard") + " was caught by " + DisplayName(b.def) + "!");
        }

        // ---- the state the host sends ~15 times a second (one copy per player: it says which slot is theirs) ----
        public byte[] PackState(int forSlot)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((byte)forSlot);
            w.Write((byte)phase); w.Write((byte)night); w.Write(nightId); w.Write(clock); w.Write(power);
            w.Write(doorL); w.Write(doorR); w.Write((sbyte)seatedBy); w.Write(result); w.Write(paused); w.Write(overtime);
            w.Write((sbyte)flickRoom); w.Write(lureCD); w.Write(flickCD);
            w.Write(blind); w.Write(flashCD); w.Write((byte)tvCam);
            w.Write((byte)weekNight); w.Write(weekDone);
            WriteDay(w);
            WriteShop(w);
            WriteDog(w);
            WriteVents(w);
            WriteRush(w);
            w.Write(eventN); w.Write(lastEvent ?? "");
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                w.Write(p.active); if (!p.active) continue;
                w.Write(p.name ?? ""); w.Write((byte)p.color);
                w.Write(p.pos.x); w.Write(p.pos.y); w.Write(p.pos.z); w.Write(p.yaw);
                w.Write(Flags(p)); w.Write(p.ko); w.Write(p.inv); w.Write(p.spawnN); w.Write(p.spawnPos.x); w.Write(p.spawnPos.y); w.Write(p.spawnPos.z);
                w.Write(p.mgUid); w.Write(p.mgKind); w.Write(p.mgProg); w.Write(p.mgStatus ?? "");
                w.Write(p.look.Pack()); w.Write(p.tix); w.Write(p.clocked);
                w.Write(p.grip); if (p.grip != 0) { WV(w, p.gripR); WV(w, p.gripL); WV(w, p.gripAim); WV(w, p.gripBody); w.Write(p.gripYaw); }
            }
            WriteJobs(w);
            w.Write((byte)bots.Count);
            foreach (var b in bots) { w.Write(b.Active && b.woke); w.Write(b.pos.x); w.Write(b.pos.z); w.Write(b.yaw); w.Write((byte)(b.st == "chase" ? 1 : b.st == "lurk" ? 2 : b.st == "bang" ? 3 : 0)); w.Write((byte)b.side); w.Write(b.mv); }
            w.Write((byte)junkers.Count);
            foreach (var j in junkers) { w.Write(j.st); w.Write(j.pos.x); w.Write(j.pos.z); w.Write(j.yaw); w.Write(j.mv); }
            w.Write((byte)pings.Count);
            foreach (var g in pings) { w.Write(g.pos.x); w.Write(g.pos.y); w.Write(g.pos.z); w.Write((byte)g.slot); w.Write(g.t); }
            WriteTaskProps(w);
            w.Flush();
            return ms.ToArray();
        }

        int lastEventSeen;
        public void ApplyState(byte[] data)
        {
            var r = new BinaryReader(new MemoryStream(data));
            me = r.ReadByte();
            var ph = (Phase)r.ReadByte(); night = r.ReadByte(); int nid = r.ReadInt32();
            clock = r.ReadSingle(); power = r.ReadSingle();
            doorL = r.ReadBoolean(); doorR = r.ReadBoolean(); seatedBy = r.ReadSByte(); result = r.ReadByte(); paused = r.ReadBoolean(); overtime = r.ReadBoolean();
            flickRoom = r.ReadSByte(); lureCD = r.ReadSingle(); flickCD = r.ReadSingle();
            blind = r.ReadBoolean(); flashCD = r.ReadSingle(); tvCam = r.ReadByte();
            weekNight = r.ReadByte(); weekDone = r.ReadBoolean();
            ReadDay(r);
            ReadShop(r);
            ReadDog(r);
            ReadVents(r);
            ReadRush(r);
            int en = r.ReadInt32(); string ev = r.ReadString();
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                bool act = r.ReadBoolean();
                if (!act) { if (i != me) p.active = false; continue; }
                string pname = r.ReadString(); int col = r.ReadByte();
                var pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); float yaw = r.ReadSingle();
                byte f = r.ReadByte(); float ko = r.ReadSingle(), inv = r.ReadSingle(); int sn = r.ReadInt32();
                var sp = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int mu = r.ReadInt32(); byte mk = r.ReadByte(), mp = r.ReadByte(); string ms = r.ReadString();
                var lk = r.ReadBytes(GuardLook.PACKED); p.tix = r.ReadInt32(); p.clocked = r.ReadBoolean();
                byte gr = r.ReadByte(); Vector3 gR = default, gL = default, gA = default, gB = default; float gY = 0;
                if (gr != 0) { gR = RV(r); gL = RV(r); gA = RV(r); gB = RV(r); gY = r.ReadSingle(); }
                if (i != me) { p.grip = gr; p.gripR = gR; p.gripL = gL; p.gripAim = gA; p.gripBody = gB; p.gripYaw = gY; }
                if (i != me) { if (ReferenceEquals(p.look, myLook)) p.look = new GuardLook(); p.look.Unpack(lk); }
                p.ko = ko; p.inv = inv; p.spawnPos = sp;
                if (i == me) { p.active = true; p.spawnN = sn; continue; }   // my own movement is mine (a new spawnN moves me, in NMPlayer)
                p.mgUid = mu; p.mgKind = mk; p.mgProg = mp; p.mgStatus = ms;
                p.active = true; p.name = pname; p.color = col; p.pos = pos; p.yaw = yaw; p.spawnN = sn; SetFlags(p, f);
            }
            ReadJobs(r);
            int nb = r.ReadByte();
            for (int i = 0; i < nb; i++)
            {
                bool on = r.ReadBoolean(); float x = r.ReadSingle(), z = r.ReadSingle(), yaw = r.ReadSingle(); byte mode = r.ReadByte(); char side = (char)r.ReadByte(); float mv = r.ReadSingle();
                if (i >= bots.Count) continue;
                var b = bots[i]; b.pos = new Vector3(x, 0, z); b.yaw = yaw; b.mv = mv; b.side = side; b.st = mode == 1 ? "chase" : mode == 2 ? "lurk" : mode == 3 ? "bang" : on ? "patrol" : "home"; b.ai = on ? 1 : 0;
            }
            int nj = r.ReadByte();
            for (int i = 0; i < nj; i++)
            {
                byte st = r.ReadByte(); float x = r.ReadSingle(), z = r.ReadSingle(), yaw = r.ReadSingle(), mv = r.ReadSingle();
                if (i >= junkers.Count) continue;
                var j = junkers[i]; j.st = st; j.pos = new Vector3(x, 0, z); j.yaw = yaw; j.mv = mv;
            }
            int np = r.ReadByte(); pings.Clear();
            for (int i = 0; i < np; i++) pings.Add(new Ping { pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), slot = r.ReadByte(), t = r.ReadSingle() });
            ReadTaskProps(r);

            if (en != lastEventSeen) { lastEventSeen = en; if (ev.Length > 0) ShowToast(ev); }
            if (nid != nightId && (ph == Phase.Night || ph == Phase.Day)) { nightId = nid; phase = ph; OnNightStartedLocal(); }
            else if (ph != phase)
            {
                phase = ph;
                if (phase == Phase.End && result == 1) SaveWin(night);   // every player keeps the week's progress
                if (phase == Phase.Lobby) ShowMenuCamera();
            }
            nightId = nid;
        }

        static byte Flags(PlayerState p) => (byte)((p.crouch ? 1 : 0) | (p.hidden ? 2 : 0) | (p.flashlight ? 4 : 0) | (p.camsOpen ? 8 : 0) | (p.mask ? 16 : 0) | (p.run ? 32 : 0));
        static void SetFlags(PlayerState p, byte f) { p.crouch = (f & 1) != 0; p.hidden = (f & 2) != 0; p.flashlight = (f & 4) != 0; p.camsOpen = (f & 8) != 0; p.mask = (f & 16) != 0; p.run = (f & 32) != 0; }

        static void WV(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 RV(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        // ---- what every other player sends ~20 times a second ----
        public byte[] PackInput()
        {
            var p = players[me];
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(myName ?? "Guard"); w.Write((byte)myColor);
            w.Write(p.pos.x); w.Write(p.pos.y); w.Write(p.pos.z); w.Write(p.yaw);
            w.Write(Flags(p)); w.Write(p.noise); w.Write(p.work); w.Write(p.spawnN);
            w.Write(p.cSeat); w.Write(p.cStand); w.Write(p.cDoorL); w.Write(p.cDoorR); w.Write(p.cBlind);
            w.Write(p.cAct); w.Write(p.actJob); w.Write(p.actStep);
            w.Write(p.cPing); w.Write(p.pingPos.x); w.Write(p.pingPos.y); w.Write(p.pingPos.z);
            w.Write(p.cTool); w.Write(p.toolKind); w.Write(p.toolRoom);
            w.Write(p.toolFrom.x); w.Write(p.toolFrom.y); w.Write(p.toolFrom.z); w.Write(p.toolAim.x); w.Write(p.toolAim.y); w.Write(p.toolAim.z);
            w.Write(p.mgUid); w.Write(p.mgKind); w.Write(p.mgProg); w.Write(p.mgStatus ?? "");
            w.Write(p.cMgDone); w.Write(p.mgDoneUid); w.Write(p.mgScore); w.Write(p.cMistake);
            w.Write(myLook.Pack()); w.Write(p.cShop); w.Write(p.shopKind); w.Write(p.shopItem); w.Write(p.cVote); w.Write(p.voteYes); w.Write(p.cClock); w.Write(p.cFuse);
            w.Write(p.cVentDoor); w.Write(p.cSeal);
            w.Write(p.cRush); w.Write(p.rushAct); w.Write(p.rushArg); w.Write(p.rushPitch);
            w.Write(p.cPet); w.Write(p.petTreat); w.Write(p.cDog); w.Write(p.dogCoat); w.Write(p.dogCollar); w.Write(p.dogName ?? "");
            w.Write(p.grip); if (p.grip != 0) { WV(w, p.gripR); WV(w, p.gripL); WV(w, p.gripAim); WV(w, p.gripBody); w.Write(p.gripYaw); }
            w.Flush();
            return ms.ToArray();
        }

        public void ApplyInput(int slot, byte[] data)
        {
            var r = new BinaryReader(new MemoryStream(data));
            var p = players[slot];
            bool fresh = !p.active;
            p.name = r.ReadString(); p.color = r.ReadByte() % COLORS.Length;
            var pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); p.yaw = r.ReadSingle();
            SetFlags(p, r.ReadByte()); p.noise = r.ReadSingle(); p.work = r.ReadInt32(); int sn = r.ReadInt32();
            p.cSeat = r.ReadInt32(); p.cStand = r.ReadInt32(); p.cDoorL = r.ReadInt32(); p.cDoorR = r.ReadInt32(); p.cBlind = r.ReadInt32();

            p.cAct = r.ReadInt32(); p.actJob = r.ReadInt32(); p.actStep = r.ReadInt32();
            p.cPing = r.ReadInt32(); p.pingPos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            p.cTool = r.ReadInt32(); p.toolKind = r.ReadByte(); p.toolRoom = r.ReadInt32();
            p.toolFrom = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); p.toolAim = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            p.mgUid = r.ReadInt32(); p.mgKind = r.ReadByte(); p.mgProg = r.ReadByte(); p.mgStatus = r.ReadString();
            p.cMgDone = r.ReadInt32(); p.mgDoneUid = r.ReadInt32(); p.mgScore = r.ReadByte(); p.cMistake = r.ReadInt32();
            var lk = r.ReadBytes(GuardLook.PACKED); if (ReferenceEquals(p.look, myLook)) p.look = new GuardLook(); p.look.Unpack(lk);
            p.cShop = r.ReadInt32(); p.shopKind = r.ReadByte(); p.shopItem = r.ReadByte(); p.cVote = r.ReadInt32(); p.voteYes = r.ReadBoolean(); p.cClock = r.ReadInt32(); p.cFuse = r.ReadInt32();
            p.cVentDoor = r.ReadInt32(); p.cSeal = r.ReadInt32();
            p.cRush = r.ReadInt32(); p.rushAct = r.ReadByte(); p.rushArg = r.ReadInt32(); p.rushPitch = r.ReadSingle();
            p.cPet = r.ReadInt32(); p.petTreat = r.ReadBoolean(); p.cDog = r.ReadInt32(); p.dogCoat = r.ReadByte(); p.dogCollar = r.ReadByte(); p.dogName = r.ReadString();
            p.grip = r.ReadByte(); if (p.grip != 0) { p.gripR = RV(r); p.gripL = RV(r); p.gripAim = RV(r); p.gripBody = RV(r); p.gripYaw = r.ReadSingle(); }
            // only take their position once they've caught up with the last move the host gave them
            if (sn == p.spawnN || fresh) p.pos = pos;
            if (fresh) { p.SyncApplied(); p.spawnN = sn; if (phase == Phase.Night || phase == Phase.Day) { p.spawnPos = SpawnPoint(slot); p.spawnN++; p.pos = p.spawnPos; } }

            if (seatedBy != slot) p.camsOpen = false;
            if (p.ko > 0) p.work = -1;
            p.active = true;
            p.heard = Time.time;
        }
    }
}
