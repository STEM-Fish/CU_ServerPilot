using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CU_RandomRooms;

internal static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 4 && args[0] == "--bpmany")
            {
                int n = int.Parse(args[1]); BlueprintLibrary bl = BlueprintLibrary.Load(args[2], args[3]);
                int minU=999,maxU=0,minB=999999,maxB=0,minI=999999,maxI=0,sumU=0,sumB=0,sumI=0, totalS=0,usedS=0,totalN=0,usedN=0, retried=0, maxSkipB=0, maxSkipI=0;
                int minBlueS=999,maxBlueS=0,minRedS=999,maxRedS=0, noSafeBlue=0, noSafeRed=0;
                var tuse = new SortedDictionary<string,int>();
                for (int sd=1; sd<=n; sd++)
                {
                    ArenaPlan pp;
                    try { pp = ArenaGenerator.Generate(sd, bl); }
                    catch (Exception ex) { Console.WriteLine("FAIL bp seed "+sd+": "+ex.Message); return 1; }
                    string ww; if (!ArenaGenerator.VerifyRules(pp, out ww) || !ArenaGenerator.VerifyReachability(pp, out ww) || !ArenaGenerator.VerifyContent(pp, out ww)) { Console.WriteLine("FAIL bp verify seed "+sd+": "+ww); return 1; }
                    if (pp.Seed != sd) retried++;
                    minU=Math.Min(minU,pp.BlueprintUses.Count); maxU=Math.Max(maxU,pp.BlueprintUses.Count); sumU+=pp.BlueprintUses.Count;
                    minB=Math.Min(minB,pp.BlueprintBuildings.Count); maxB=Math.Max(maxB,pp.BlueprintBuildings.Count); sumB+=pp.BlueprintBuildings.Count;
                    minI=Math.Min(minI,pp.BlueprintItems.Count); maxI=Math.Max(maxI,pp.BlueprintItems.Count); sumI+=pp.BlueprintItems.Count;
                    int nbl=pp.BlueSpawnXs==null?0:pp.BlueSpawnXs.Count, nrd=pp.RedSpawnXs==null?0:pp.RedSpawnXs.Count;
                    minBlueS=Math.Min(minBlueS,nbl); maxBlueS=Math.Max(maxBlueS,nbl); minRedS=Math.Min(minRedS,nrd); maxRedS=Math.Max(maxRedS,nrd);
                    if(nbl<=1) noSafeBlue++; if(nrd<=0) noSafeRed++;
                    foreach (RoomInfo rr in pp.Rooms)
                    {
                        if (rr.Tier=="Small") totalS++; if (rr.Tier=="Normal") totalN++;
                    }
                    foreach (BlueprintPlacement u in pp.BlueprintUses) { if (u.Tier=="Small") usedS++; else if (u.Tier=="Normal") usedN++; int tc; tuse.TryGetValue(u.Template,out tc); tuse[u.Template]=tc+1; maxSkipB=Math.Max(maxSkipB,u.BuildingsSkipped); maxSkipI=Math.Max(maxSkipI,u.ItemsSkipped); }
                }
                Console.WriteLine("BPMANY OK "+n+" seeds; retried="+retried+"; uses="+minU+".."+maxU+" avg="+((double)sumU/n).ToString("0.0")+"; bpBuildings="+minB+".."+maxB+" avg="+((double)sumB/n).ToString("0.0")+"; bpItems="+minI+".."+maxI+" avg="+((double)sumI/n).ToString("0.0"));
                Console.WriteLine("coverage Small="+usedS+"/"+totalS+" Normal="+usedN+"/"+totalN+" maxSkippedPerRoomB="+maxSkipB+" maxSkippedPerRoomI="+maxSkipI+" templates="+JoinTiers(tuse));
                Console.WriteLine("spawnSafeColumns blue="+minBlueS+".."+maxBlueS+" red="+minRedS+".."+maxRedS+" noSafeBlue="+noSafeBlue+" noSafeRed="+noSafeRed);
                return 0;
            }
            if (args.Length >= 3 && args[0] == "--bpstats")
            {
                BlueprintLibrary lib = BlueprintLibrary.Load(args[1], args[2]);
                Console.WriteLine(lib.Summary());
                foreach (BlueprintTemplate t in lib.Templates) Console.WriteLine("TEMPLATE " + t.SourceName + " tier=" + t.Tier + " " + t.Width + "x" + t.Height + " cells=" + t.NonAirBlocks + " buildings=" + t.Buildings.Count + " climb=" + t.ClimbableCount + " items=" + t.Items.Count + " prefix=" + t.Label);
                foreach (BlueprintTemplate t in lib.Templates) { foreach (BlueprintBuilding b in t.Buildings) Console.WriteLine("  B " + t.SourceName + " " + b.id + " " + b.x.ToString("0.0") + "," + b.y.ToString("0.0") + " anchor=" + b.blockX + "," + b.blockY + " climb=" + b.hasClimbable); }
                return 0;
            }
            if (args.Length >= 4 && args[0] == "--bp")
            {
                int bpseed = int.Parse(args[1]);
                BlueprintLibrary bplib = BlueprintLibrary.Load(args[2], args[3]);
                ArenaPlan bp1 = ArenaGenerator.Generate(bpseed, bplib);
                string bpwhy;
                if (!ArenaGenerator.VerifyRules(bp1, out bpwhy)) throw new Exception(bpwhy);
                if (!ArenaGenerator.VerifyReachability(bp1, out bpwhy)) throw new Exception(bpwhy);
                if (!ArenaGenerator.VerifyContent(bp1, out bpwhy)) throw new Exception(bpwhy);
                Console.WriteLine(bplib.Summary());
                Console.WriteLine(ArenaGenerator.Describe(bp1));
                Console.WriteLine("BPNOTE " + bp1.BlueprintStampNote);
                foreach (BlueprintPlacement u in bp1.BlueprintUses) Console.WriteLine("USE " + u.Tier + " room=" + u.RoomName + " <- " + u.Template + " blocks=" + u.BlocksApplied + "/skip" + u.BlocksSkippedProtected + " b=" + u.Buildings + "/skip" + u.BuildingsSkipped + " i=" + u.Items + "/skip" + u.ItemsSkipped);
                if (args.Length >= 5) WritePpm(bp1, args[4]);
                if (args.Length >= 6) WriteMeta(bp1, args[5]);
                return 0;
            }
            if (args.Length >= 2 && args[0] == "--roomstats")
            {
                var ww0 = new List<string>();
                BlueprintLibrary rl = RoomBlueprintStore.LoadLibrary(args[1], ww0);
                Console.WriteLine("ROOMLIB templates=" + rl.Templates.Count + " rawBlocks=" + rl.RawBlockChanges + " buildings=" + rl.RawBuildings + " items=" + rl.RawItems + " warnings=" + ww0.Count);
                foreach (BlueprintTemplate t in rl.Templates) Console.WriteLine("RTEMPLATE " + t.SourceName + " tier=" + t.Tier + " " + t.Width + "x" + t.Height + " cells=" + t.NonAirBlocks + " fluids=" + t.FluidCells + " buildings=" + t.Buildings.Count + " climb=" + t.ClimbableCount + " items=" + t.Items.Count);
                foreach (string w in ww0) Console.WriteLine("WARN " + w);
                return 0;
            }
            if (args.Length >= 3 && args[0] == "--bpseedrooms")
            {
                var wwD = new List<string>(); BlueprintLibrary blD = RoomBlueprintStore.LoadLibrary(args[2], wwD);
                ArenaPlan pd = ArenaGenerator.Generate(int.Parse(args[1]), blD);
                Console.WriteLine(ArenaGenerator.Describe(pd));
                foreach (BlueprintPlacement ud in pd.BlueprintUses)
                {
                    if (ud.KeptPercent >= 35f) continue;
                    RoomInfo rd = pd.Rooms.First(r => r.Name == ud.RoomName);
                    Console.WriteLine("LOW " + ud.RoomName + " tier=" + rd.Tier + " " + rd.Width + "x" + rd.Height + " seed=" + pd.Seed + " kept=" + ud.KeptPercent.ToString("0.0") + "%");
                    foreach (RopeInfo rp in pd.Ropes)
                    {
                        if (rp.LowerRoom == rd.Id) Console.WriteLine(" lower ROPE x=" + rp.XMin + ".." + (rp.XMin + rp.Width - 1) + " y=" + rp.YMin + ".." + rp.YMax + " width=" + rp.Width + " relx=" + (rp.XMin - rd.IX0));
                        if (rp.UpperRoom == rd.Id) Console.WriteLine(" upper ROPE x=" + rp.XMin + ".." + (rp.XMin + rp.Width - 1) + " y=" + rp.YMin + ".." + rp.YMax + " width=" + rp.Width + " relx=" + (rp.XMin - rd.IX0));
                    }
                    foreach (LinkInfo li in pd.Links)
                        if (li.Kind != EdgeKind.Rope && (li.XMin == rd.IX1 || li.XMax + 1 == rd.IX0)) Console.WriteLine(" DOOR val " + li.Kind + " x=" + li.XMin + ".." + li.XMax + " y=" + li.Y + " h=" + li.Height + " relx=" + (li.XMin - rd.IX0));
                    foreach (VentInfo vi in pd.Vents) if (vi.TargetRoom == rd.Id) Console.WriteLine(" VENT target relx=" + (vi.XMin - rd.IX0) + " w=" + vi.Width);
                }
                if (args.Length >= 5) WritePpm(pd, args[4]);
                return 0;
            }
                        if (args.Length >= 3 && args[0] == "--bpmanyrooms")
            {
                int nr = int.Parse(args[1]); var wwR = new List<string>(); BlueprintLibrary blr = RoomBlueprintStore.LoadLibrary(args[2], wwR);
                if (blr.Templates.Count == 0) throw new Exception("room library empty: " + args[2]);
                int minU=999,maxU=0,minB=999999,maxB=0,minI=999999,maxI=0,retried=0;
                var tt = new SortedDictionary<string,int>(); var uu = new SortedDictionary<string,int>();
                var tuseR = new SortedDictionary<string,int>(); int zeroTotal=0, lowRetain=0, severeClip=0, gridUses=0; double sumKeep=0; var missingTpl = new HashSet<string>(); var zeroRoom= new SortedDictionary<string,int>(); var keepSum=new SortedDictionary<string,double>(); var keepN=new SortedDictionary<string,int>(); var keepMin=new SortedDictionary<string,double>();
                for (int sd=1; sd<=nr; sd++)
                {
                    Console.Error.WriteLine("[bpm progress] start seed=" + sd + " t=" + DateTime.Now.ToString("HH:mm:ss")); Console.Error.Flush();
                    ArenaPlan pp;
                    try { pp = ArenaGenerator.Generate(sd, blr); } catch (Exception ex) { Console.WriteLine("FAIL bpmanyrooms seed "+sd+": "+ex.Message); return 1; }
                    string ww; if (!ArenaGenerator.VerifyRules(pp, out ww) || !ArenaGenerator.VerifyReachability(pp, out ww) || !ArenaGenerator.VerifyContent(pp, out ww)) { Console.WriteLine("FAIL bpmanyrooms verify seed "+sd+": "+ww); return 1; }
                    if (pp.Seed != sd) retried++;
                    minU=Math.Min(minU,pp.BlueprintUses.Count); maxU=Math.Max(maxU,pp.BlueprintUses.Count);
                    minB=Math.Min(minB,pp.BlueprintBuildings.Count); maxB=Math.Max(maxB,pp.BlueprintBuildings.Count);
                    minI=Math.Min(minI,pp.BlueprintItems.Count); maxI=Math.Max(maxI,pp.BlueprintItems.Count);
                    var gn = new HashSet<string>(); var ttt = new SortedDictionary<string,int>();
                    for (int i=0;i<pp.Rooms.Count-3;i++) { RoomInfo rr=pp.Rooms[i]; gn.Add(rr.Name); int cc; tt.TryGetValue(rr.Tier,out cc); tt[rr.Tier]=cc+1; }
                    foreach (BlueprintPlacement u in pp.BlueprintUses) { bool isGrid=gn.Contains(u.RoomName); if (isGrid) { int cc; uu.TryGetValue(u.Tier,out cc); uu[u.Tier]=cc+1; } BlueprintTemplate ut = blr.Templates.FirstOrDefault(x=>x.SourceName==u.Template); int tc; tuseR.TryGetValue(u.Template,out tc); tuseR[u.Template]=tc+1; if (isGrid && ut!=null) { int tot=ut.NonAirBlocks+ut.Buildings.Count+ut.Items.Count; int got=u.BlocksApplied+u.Buildings+u.Items; gridUses++; sumKeep += tot>0 ? (double)got/tot : 1.0; if (got==0) { zeroTotal++; int zc; zeroRoom.TryGetValue(u.Template,out zc); zeroRoom[u.Template]=zc+1; } if (tot>0 && got*100 < tot*35) { lowRetain++; if(lowRetain<=25) Console.WriteLine("LOW seed="+sd+" room="+u.RoomName+" tier="+u.Tier+" tpl="+u.Template+" got="+got+"/"+tot+" b="+u.BlocksApplied+"/"+ut.NonAirBlocks+" bld="+u.Buildings+"/"+ut.Buildings.Count+" it="+u.Items+"/"+ut.Items.Count+" skipB="+u.BuildingsSkipped+" skipI="+u.ItemsSkipped+" skippedCells="+u.BlocksSkippedProtected); } if (tot>0 && got*100 < tot*60) severeClip++; double kk=tot>0?(double)got/tot:1.0; double ks; keepSum.TryGetValue(u.Template,out ks); keepSum[u.Template]=ks+kk; int kn; keepN.TryGetValue(u.Template,out kn); keepN[u.Template]=kn+1; double km; if(!keepMin.TryGetValue(u.Template,out km)||kk<km) keepMin[u.Template]=kk; } }
                    foreach (BlueprintTemplate bt in blr.Templates) if (bt.Tier!="Spawn" && bt.Tier!="Lounge" && !tuseR.ContainsKey(bt.SourceName)) missingTpl.Add(bt.SourceName);
                }
                Console.WriteLine("BPMANYROOMS OK "+nr+" seeds; retried="+retried+"; uses="+minU+".."+maxU+"; bpBuildings="+minB+".."+maxB+"; bpItems="+minI+".."+maxI);
                Console.WriteLine("TOTAL " + JoinTiers(tt));
                Console.WriteLine("USED " + JoinTiers(uu));
                Console.WriteLine("TUSE " + string.Join(" ", tuseR.Select(kv=>kv.Key+"="+kv.Value)));
                Console.WriteLine("KEEP gridUses="+gridUses+" avgRetained="+(gridUses==0?0:sumKeep/gridUses).ToString("0.0%")+" zeroTotal="+zeroTotal+" low(<35%)= "+lowRetain+" lowList="+string.Join(",",zeroRoom.Select(kv=>kv.Key+":"+kv.Value))+" clipped(<60%)= "+severeClip+" missingTemplates="+string.Join(",",missingTpl));
                Console.WriteLine("KEEPBY "+string.Join(" ",keepN.Select(kv=>kv.Key+":avg"+((keepSum[kv.Key]/kv.Value)*100).ToString("0")+"%/min"+(keepMin[kv.Key]*100).ToString("0")+"%/n"+kv.Value)));
                return 0;
            }
            if (args.Length >= 2 && args[0] == "--raw")
            {
                ArenaPlan raw = ArenaGenerator.GenerateUnchecked(int.Parse(args[1]));
                string rw; bool okr=ArenaGenerator.VerifyRules(raw,out rw); Console.WriteLine("rules="+okr+" "+rw);
                bool okv=ArenaGenerator.VerifyReachability(raw,out rw); Console.WriteLine("reach="+okv+" "+rw);
                Console.WriteLine(ArenaGenerator.Describe(raw));
                if (args.Length>=3) WritePpm(raw,args[2]);
                if (args.Length>=4) WriteMeta(raw,args[3]);
                return 0;
            }
            if (args.Length >= 1 && args[0] == "--building")
            {
                ArenaPlan bp = BuildingMapGenerator.Generate();
                string whyB; if (!BuildingMapGenerator.Verify(bp, out whyB)) throw new Exception(whyB);
                var counts = new Dictionary<string,int>();
                foreach (RoomInfo rr in bp.Rooms) { int n; counts.TryGetValue(rr.Tier, out n); counts[rr.Tier]=n+1; }
                var sbB = new StringBuilder(); foreach (var kv in counts) { if (sbB.Length>0) sbB.Append(','); sbB.Append(kv.Key).Append(':').Append(kv.Value); }
                Console.WriteLine("BUILDING OK " + whyB + "; links=" + bp.Links.Count + "; ropes=" + bp.Ropes.Count + "; vents=" + bp.Vents.Count + "; loot=" + bp.Loot.Count + "; tiers=" + sbB);
                if (args.Length >= 2) WritePpm(bp, args[1]);
                if (args.Length >= 3) WriteMeta(bp, args[2]);
                if (args.Length >= 4) File.WriteAllText(args[3], BuildingMapGenerator.ManifestJson(bp), new UTF8Encoding(false));
                return 0;
            }
            if (args.Length >= 1 && args[0] == "--stats")
            {
                int n = args.Length > 1 ? int.Parse(args[1]) : 200;
                int minWalk=999,maxWalk=0,minCrouch=999,minCrawl=999,minBarbed=999,minRope=999,minGrid=999,maxGrid=0;
                int minVents=999,maxVents=0,maxVentLen=0,longVents=0,retried=0;
                int minOuterH=999,maxOuterH=0,minInnerH=999,maxInnerH=0,maxCorridor=0,maxWidth=0;
                int minRouteMid=999,maxRouteMid=0,minWalkPct=100,maxLowPct=0,maxRope=0;
                int minDecor=999999,maxDecor=0,minLoot=999999,maxLoot=0;
                var tiers=new SortedDictionary<string,int>(); var themes=new SortedDictionary<string,int>();
                for (int seed=1; seed<=n; seed++)
                {
                    ArenaPlan p;
                    try { p=ArenaGenerator.Generate(seed); }
                    catch (Exception ex) { Console.WriteLine("FAIL generate seed "+seed+": "+ex.Message); return 1; }
                    if (p.Seed!=seed) retried++;
                    string why;
                    if (!ArenaGenerator.VerifyRules(p,out why)) { Console.WriteLine("FAIL rules seed "+seed+": "+why); return 1; }
                    if (!ArenaGenerator.VerifyReachability(p,out why)) { Console.WriteLine("FAIL reach seed "+seed+": "+why); return 1; }
                    if (!ArenaGenerator.VerifyContent(p,out why)) { Console.WriteLine("FAIL content seed "+seed+": "+why); return 1; }
                    if (!VerifyEnvelopes(p,out why)) { Console.WriteLine("FAIL shell seed "+seed+": "+why); return 1; }
                    int w=0,c=0,cr=0,bb=0,rr=0;
                    foreach (LinkInfo l in p.Links)
                    {
                        if (l.Kind==EdgeKind.Walk) w++; else if (l.Kind==EdgeKind.Crouch) c++; else if (l.Kind==EdgeKind.Crawl) cr++; else if (l.Kind==EdgeKind.Barbed) bb++; else rr++;
                        if (l.Kind!=EdgeKind.Rope && l.Height>3) maxCorridor=Math.Max(maxCorridor,l.XMax-l.XMin+1);
                        if ((l.Kind==EdgeKind.Walk||l.Kind==EdgeKind.Barbed) && l.Height<ArenaGenerator.WalkMinHeight) { Console.WriteLine("FAIL walk height seed "+seed); return 1; }
                        if (l.Kind==EdgeKind.Walk && l.Height>ArenaGenerator.WalkMaxHeight) { Console.WriteLine("FAIL walk too high seed "+seed); return 1; }
                    }
                    minWalk=Math.Min(minWalk,w); maxWalk=Math.Max(maxWalk,w); minCrouch=Math.Min(minCrouch,c); minCrawl=Math.Min(minCrawl,cr); minBarbed=Math.Min(minBarbed,bb); minRope=Math.Min(minRope,rr); maxRope=Math.Max(maxRope,rr);
                    int hcount=w+c+cr+bb; int routeMid=ArenaGenerator.ShortestRoomPathEdges(p)-1;
                    minRouteMid=Math.Min(minRouteMid,routeMid); maxRouteMid=Math.Max(maxRouteMid,routeMid);
                    minWalkPct=Math.Min(minWalkPct,w*100/hcount); maxLowPct=Math.Max(maxLowPct,(c+cr)*100/hcount);
                    int grid=p.Rooms.Count-3; minGrid=Math.Min(minGrid,grid); maxGrid=Math.Max(maxGrid,grid);
                    for (int i=0;i<grid;i++) { RoomInfo r=p.Rooms[i]; minOuterH=Math.Min(minOuterH,r.Y1-r.Y0); maxOuterH=Math.Max(maxOuterH,r.Y1-r.Y0); minInnerH=Math.Min(minInnerH,r.Height); maxInnerH=Math.Max(maxInnerH,r.Height); maxWidth=Math.Max(maxWidth,r.X1-r.X0); int tc; tiers.TryGetValue(r.Tier,out tc); tiers[r.Tier]=tc+1; }
                    int vlong=0; foreach (VentInfo v in p.Vents) { maxVentLen=Math.Max(maxVentLen,v.Length); if (v.Length>ArenaGenerator.MaxCorridorLength) vlong++; }
                    minVents=Math.Min(minVents,p.Vents.Count); maxVents=Math.Max(maxVents,p.Vents.Count); longVents+=vlong;
                    minDecor=Math.Min(minDecor,p.DecorCells); maxDecor=Math.Max(maxDecor,p.DecorCells); minLoot=Math.Min(minLoot,p.Loot.Count); maxLoot=Math.Max(maxLoot,p.Loot.Count);
                    for (int i=0;i<grid;i++) { int tc; themes.TryGetValue(p.Rooms[i].Theme,out tc); themes[p.Rooms[i].Theme]=tc+1; }
                }
                Console.WriteLine("OK "+n+" seeds; grid="+minGrid+".."+maxGrid+" rooms="+(minGrid+3)+".."+(maxGrid+3)+" walk="+minWalk+".."+maxWalk+" crouch="+minCrouch+" crawl="+minCrawl+" barbed="+minBarbed+" ropes="+minRope+".."+maxRope+" vents="+minVents+".."+maxVents+" maxVentLen="+maxVentLen+" longVentTotal="+longVents+" retries="+retried);
                Console.WriteLine("outerH="+minOuterH+".."+maxOuterH+" innerH="+minInnerH+".."+maxInnerH+" maxRoomOuterW="+maxWidth+" maxLongCorridor="+maxCorridor+" maxRopes="+maxRope+" routeMid="+minRouteMid+".."+maxRouteMid+" minWalkShare="+minWalkPct+"% maxLowShare="+maxLowPct+"% tiers="+JoinTiers(tiers));
                Console.WriteLine("decorCells="+minDecor+".."+maxDecor+" autoLamps="+minLoot+".."+maxLoot+" (corridor only; room lamps=0) themes="+JoinTiers(themes));
                return 0;
            }
            int wanted = args.Length > 0 ? int.Parse(args[0]) : 1;
            ArenaPlan plan = ArenaGenerator.Generate(wanted);
            string why2; if (!ArenaGenerator.VerifyRules(plan,out why2)) throw new Exception(why2);
            if (!ArenaGenerator.VerifyReachability(plan,out why2)) throw new Exception(why2);
            if (!VerifyEnvelopes(plan,out why2)) throw new Exception(why2);
            Console.WriteLine(ArenaGenerator.Describe(plan));
            Console.WriteLine("RULES "); ArenaGenerator.VerifyRules(plan,out why2); Console.WriteLine(why2);
            if (args.Length>=2) WritePpm(plan,args[1]);
            if (args.Length>=3) WriteMeta(plan,args[2]);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 2; }
    }

    static string JoinTiers(SortedDictionary<string,int> t)
    {
        var sb=new StringBuilder(); foreach (var kv in t) { if (sb.Length>0) sb.Append(','); sb.Append(kv.Key).Append(':').Append(kv.Value); } return sb.ToString();
    }

    static bool VentCovers(ArenaPlan p, int x, int y)
    {
        foreach (VentInfo v in p.Vents)
        {
            int rootH=p.Links[v.RootLink].Height;
            if (x >= v.XMin-2 && x <= v.XMax+2 && y >= v.YMin+rootH && y < v.YMax) return true;
        }
        return false;
    }

    static bool VerifyEnvelopes(ArenaPlan p, out string why)
    {
        why=""; const int S=ArenaPlan.Size;
        for (int x=0;x<S;x++) for (int y=0;y<ArenaGenerator.BottomVoid;y++) if (p.Blocks[x*S+y]!=ArenaGenerator.Air) { why="bottom void not air at "+x+","+y; return false; }
        for (int li=0;li<p.Links.Count;li++)
        {
            LinkInfo l=p.Links[li]; if (l.Kind==EdgeKind.Rope) continue;
            int F=l.Y, h=l.Height;
            for (int x=l.XMin;x<=l.XMax;x++)
            {
                for (int y=F;y<F+h;y++) if (p.Blocks[x*S+y]!=ArenaGenerator.Air) { why="corridor interior blocked at "+x+","+y; return false; }
                // A vent branch (root or unrelated vertical run) may replace a corridor floor/roof shell with its
                // own two-layer casing; skip shell checks where such a cased vent covers this exact tile.
                if (!VentCovers(p,x,F-1) && p.Blocks[x*S+F-1]!=ArenaGenerator.Alloy) { why="corridor inner floor not alloy at "+x+","+(F-1); return false; }
                if (!VentCovers(p,x,F-2) && p.Blocks[x*S+F-2]!=ArenaGenerator.Steel) { why="corridor outer floor not steel at "+x+","+(F-2); return false; }
                if (!VentCovers(p,x,F+h) && p.Blocks[x*S+F+h]!=ArenaGenerator.Alloy) { why="corridor inner roof not alloy at "+x+","+(F+h); return false; }
                if (!VentCovers(p,x,F+h+1) && p.Blocks[x*S+F+h+1]!=ArenaGenerator.Steel) { why="corridor outer roof not steel at "+x+","+(F+h+1); return false; }
            }
        }
        foreach (VentInfo v in p.Vents)
        {
            int w=v.Width; if (w!=ArenaGenerator.VentWidth) { why="vent width not4: "+w; return false; }
            if (!ArenaGenerator.IsSmallTier(p.Rooms[v.TargetRoom].Tier)) { why="vent target not Small-family room id="+v.TargetRoom; return false; }
            int yStart=v.YMin+p.Links[v.RootLink].Height;
            for (int y=yStart;y<v.YMax;y++)
            {
                for (int x=v.XMin;x<=v.XMax;x++) if (p.Blocks[x*S+y]!=ArenaGenerator.Air) { why="vent interior blocked at "+x+","+y; return false; }
                if (p.Blocks[(v.XMin-1)*S+y]!=ArenaGenerator.Alloy || p.Blocks[(v.XMin-2)*S+y]!=ArenaGenerator.Steel) { why="vent left shell bad y="+y; return false; }
                if (p.Blocks[(v.XMax+1)*S+y]!=ArenaGenerator.Alloy || p.Blocks[(v.XMax+2)*S+y]!=ArenaGenerator.Steel) { why="vent right shell bad y="+y; return false; }
            }
            for (int x=v.XMin;x<=v.XMax;x++) if (p.Blocks[x*S+v.YMax]!=ArenaGenerator.Air) { why="vent mouth blocked"; return false; }
        }
        return true;
    }

    static string R3(float v) { return v.ToString("R", CultureInfo.InvariantCulture); }

    static void WritePpm(ArenaPlan p, string path)
    {
        const int S=ArenaPlan.Size; byte[] row=new byte[S*3];
        using (var fs=new FileStream(path,FileMode.Create))
        {
            byte[] h=Encoding.ASCII.GetBytes("P6\n"+S+" "+S+"\n255\n"); fs.Write(h,0,h.Length);
            for (int y=S-1;y>=0;y--)
            {
                for (int x=0;x<S;x++)
                {
                    ushort v=p.Blocks[x*S+y]; byte r=18,g=23,b=32;
                    if (v==ArenaGenerator.InfiniteRock) { r=23; g=23; b=29; }
                    else if (v==ArenaGenerator.Steel) { r=110; g=130; b=150; }
                    else if (v==ArenaGenerator.Alloy) { r=195; g=140; b=70; }
                    else if (v==ArenaGenerator.Scaffold) { r=85; g=100; b=105; }
                    else if (v==ArenaGenerator.Wood) { r=140; g=95; b=55; }
                    else if (v==ArenaGenerator.Glass) { r=110; g=195; b=210; }
                    else if (v==ArenaGenerator.Concrete) { r=140; g=140; b=140; }
                    else if (v==ArenaGenerator.Brick) { r=175; g=95; b=85; }
                    else if (v==ArenaGenerator.Marble) { r=190; g=185; b=165; }
                    else if (v==ArenaGenerator.Rubber) { r=70; g=60; b=70; }
                    else if (v==ArenaGenerator.Log) { r=95; g=60; b=35; }
                    else if (v==ArenaGenerator.Leaves) { r=60; g=150; b=70; }
                    else if (v==ArenaGenerator.Grass) { r=120; g=200; b=90; }
                    else if (v==ArenaGenerator.Copper) { r=210; g=115; b=55; }
                    int o=x*3; row[o]=r; row[o+1]=g; row[o+2]=b;
                }
                fs.Write(row,0,row.Length);
            }
        }
    }

    static void WriteMeta(ArenaPlan p, string path)
    {
        var sb=new StringBuilder(); sb.AppendLine("seed\t"+p.Seed+"\trooms\t"+p.Rooms.Count+"\tgrid\t"+(p.Rooms.Count-3)+"\thallCol\t"+p.HallCol);
        foreach (RoomInfo r in p.Rooms) sb.AppendLine("ROOM\t"+r.Id+"\t"+r.Name+"\t"+r.Tier+"\t"+r.X0+"\t"+r.Y0+"\t"+r.X1+"\t"+r.Y1+"\t"+r.Theme);
        foreach (LinkInfo l in p.Links) sb.AppendLine("LINK\t"+l.A+"\t"+l.B+"\t"+l.Kind+"\t"+l.XMin+"\t"+l.XMax+"\t"+l.Y+"\t"+l.Height);
        foreach (RopeInfo r in p.Ropes) sb.AppendLine("ROPE\t"+r.LowerRoom+"\t"+r.UpperRoom+"\t"+R3(r.X)+"\t"+R3(r.YBottom)+"\t"+R3(r.YTop)+"\t"+r.XMin+"\t"+r.Width+"\t"+r.YMin+"\t"+r.YMax);
        foreach (VentInfo v in p.Vents) sb.AppendLine("VENT\t"+v.RootLink+"\t"+v.TargetRoom+"\t"+v.XMin+"\t"+v.XMax+"\t"+v.YMin+"\t"+v.YMax+"\t"+v.Width+"\t"+v.Length);
        foreach (FenceInfo f in p.Fences) sb.AppendLine("FENCE\t"+f.LinkIndex+"\t"+R3(f.X)+"\t"+R3(f.Y));
        foreach (LootInfo e in p.Loot) sb.AppendLine("ENT\t"+e.Prefab+"\t"+e.Tag+"\t"+R3(e.X)+"\t"+R3(e.Y)+"\t"+e.BlockX+"\t"+e.BlockY+"\t"+e.FlipX+"\t"+R3(e.Span));
        File.WriteAllText(path,sb.ToString(),new UTF8Encoding(false));
    }
}