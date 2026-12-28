using System;
using System.Collections.Generic;
using System.Text;

namespace CU_RandomRooms
{
    public enum EdgeKind { Walk, Crouch, Crawl, Barbed, Rope }

    public sealed class RoomInfo
    {
        public int Id, X0, Y0, X1, Y1, Col, Row;
        public string Name = "", Theme = "", Tier = "";
        public int Floor { get { return Y0 + 2; } }
        public int IX0 { get { return X0 + 2; } }
        public int IX1 { get { return X1 - 2; } }
        public int IY1 { get { return Y1 - 2; } }
        public int Width { get { return IX1 - IX0; } }
        public int Height { get { return IY1 - Floor; } }
    }

    public sealed class LinkInfo
    {
        public int A, B;
        public EdgeKind Kind;
        public int XMin, XMax, Y, Height;
    }

    public sealed class RopeInfo
    {
        public int LowerRoom, UpperRoom;
        public float X, YBottom, YTop;
        public int XMin, Width, YMin, YMax;
    }

    public sealed class VentInfo
    {
        public int RootLink, TargetRoom;
        public int XMin, XMax, YMin, YMax, Width;
        public int Length { get { return YMax - YMin; } }
    }

    public sealed class LootInfo
    {
        public string Prefab = "";
        public float X, Y, Rotation;
        // Optional support block for BuildingEntity.requireGround checks; -1 means no override.
        public int BlockX = -1, BlockY = -1;
        public bool FlipX;
        public string Tag = "";
        public float Span; // ladder climb height in tiles (0 = leave prefab default)
    }

    public sealed class FenceInfo
    {
        public float X, Y;
        public int LinkIndex;
        // BuildingEntity.blockPlacedOn must be the solid tile under the wire's feet; the default
        // (0,0) points at air, so CheckSeating would destroy a fence as soon as it is visible.
        public int BlockX, BlockY;
    }

    public sealed class ArenaPlan
    {
        public const int Size = 1024;
        public ushort[] Blocks = new ushort[Size * Size];
        /// <summary>Per-tile authored fluid byte grid. BlueprintPlacer copies source fluids into this.</summary>
        public byte[] Fluids = new byte[Size * Size];
        public bool[] Banned = new bool[Size * Size];
        public int Seed;
        public int HallCol;
        public List<RoomInfo> Rooms = new List<RoomInfo>();
        public List<List<RoomInfo>> Bands = new List<List<RoomInfo>>();
        public List<LinkInfo> Links = new List<LinkInfo>();
        public List<RopeInfo> Ropes = new List<RopeInfo>();
        public List<VentInfo> Vents = new List<VentInfo>();
        public List<LootInfo> Loot = new List<LootInfo>();
        public List<FenceInfo> Fences = new List<FenceInfo>();
        public int DecorCells;
        // v0.22: authored room blueprints stamped into random rooms (full entity state is kept separately
        // from Loot so the procedural corridor-lamp rules stay untouched).
        public List<BlueprintPlacement> BlueprintUses = new List<BlueprintPlacement>();
        public List<BlueprintBuilding> BlueprintBuildings = new List<BlueprintBuilding>();
        public List<BlueprintItem> BlueprintItems = new List<BlueprintItem>();
        public List<int> BlueSpawnXs = new List<int>();
        public List<int> RedSpawnXs = new List<int>();
        // v0.27: when blueprints exist, only size tiers with an actual authored template are generated.
        // Null = unfiltered (the procedural test generator still produces all eight tiers).
        public HashSet<string> EnabledTiers;
        public bool HasLoungeBlueprint;
        public string BlueprintStampNote = "";
        public RoomInfo Blue = null, Red = null, Hall = null;
        public ushort Get(int x, int y) { return Blocks[x * Size + y]; }
        public RoomInfo Grid(int r, int c) { return Bands[r][c]; }
    }

    internal sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)seed; if (s == 0) s = 0x9E3779B9u; s ^= 0xA5A5A5A5u; if (s == 0) s = 1; }
        public uint NextUInt() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
        public int Next(int max) { if (max <= 0) return 0; return (int)(NextUInt() % (uint)max); }
        public int Range(int min, int max) { if (max <= min) return min; return min + Next(max - min); }
        public bool Chance(int percent) { return Next(100) < percent; }
        public void Shuffle<T>(IList<T> a) { for (int i = a.Count - 1; i > 0; i--) { int j = Next(i + 1); T t = a[i]; a[i] = a[j]; a[j] = t; } }
    }

    /// <summary>
    /// Pure tile generator, no UnityEngine dependency.
    /// 2026-12-19 v2: dense variable-size rooms, shelled corridors, and branched low vent ducts.
    /// </summary>
    public static class ArenaGenerator
    {
        public const ushort Air = 0, Concrete = 5, Steel = 6, Glass = 7, Rubber = 8, Alloy = 10, Wood = 11, Marble = 17, Brick = 20, Scaffold = 21, InfiniteRock = 14;
        public const ushort Soil = 16, Grass = 23, Log = 24, Leaves = 25, Copper = 34;
        public const int BottomVoid = 68;
        public const int RowCount = 5;
        public const int ZoneLeft = 224, ZoneRight = 800, RoomTopLimit = 928; // v0.27.10: playable room zone narrowed from 128..896 to 224..800 (576-wide, still centred on 512); room band leftX=228,rightEdge=796.
        public const int GapMin = 10, GapMax = 24, GapLongChance = 8, GapLongMin = 50, GapLongMax = 100;
        public const int WalkMinHeight = 8, WalkMaxHeight = 12;
        public const int CrouchHeight = 4, CrawlHeight = 2;
        public const int MaxCorridorLength = 130;
        public const int MaxRoomOuterHeight = 80, MinRoomInnerHeight = 20;
        // Wide, cased rope wells. They are only allowed between two Small rooms, and the whole
        // metal envelope must fit inside both Small interiors.
        public const int RopeWidth = 5, RopeDoorHeight = 10;
        // Vertical vent branches are 3-wide ducts (<=3); they are exempt from the 130-tile length cap
        // just like the 1/2-high crawl runs. Roots can be a 2-high crawl or 4-high crouch duct.
        public const int VentWidth = 3;
        // Spawn rooms sit on the middle row (floor 500), left/right at world centre.
        // Outer height is unchanged at 26 (inner height 22).
        public const int SpawnFloor = 430, SpawnOuterHeight = 26;
        public const int SpawnBand = 2;
        // A Blue-to-Red route must pass at least this many grid rooms BETWEEN the two spawn rooms.
        public const int MinRouteIntermediateRooms = 6;

        static readonly int[] RowFloor = { 140, 285, 430, 575, 720 };
        // Extra-room mix after every band has already reserved one of each tier.
        // v0.23: no XXL; two extra Small shapes and two extra Normal shapes make the bands denser.
        static readonly int[] TierWeights = { 42, 22, 20, 6, 4, 4, 2, 1 };

        struct TierDef
        {
            public string Name; public int OuterW, OuterH;
        }
        // Fixed size classes. All numbers are outer envelope dimensions; usable interior is 4 less in both axes.
        // v0.23 fixed classes (outer envelope; interior is 4 less both axes):
        // Small 28x24, SmallWide 36x24, SmallTall 28x32,
        // Normal 44x36, NormalWide 56x36, NormalTall 44x44,
        // Large 64x52, XL 92x68. XXL is retired.
        static readonly TierDef[] Tiers =
        {
            new TierDef { Name = "Small",      OuterW = 28, OuterH = 24 },
            new TierDef { Name = "SmallWide",  OuterW = 36, OuterH = 24 },
            new TierDef { Name = "SmallTall",  OuterW = 28, OuterH = 32 },
            new TierDef { Name = "Normal",     OuterW = 44, OuterH = 36 },
            new TierDef { Name = "NormalWide", OuterW = 56, OuterH = 36 },
            new TierDef { Name = "NormalTall", OuterW = 44, OuterH = 44 },
            new TierDef { Name = "Large",      OuterW = 64, OuterH = 52 },
            new TierDef { Name = "XL",         OuterW = 92, OuterH = 68 }
        };
        public static bool IsSmallTier(string t) { return t == "Small" || t == "SmallWide" || t == "SmallTall"; }
        // In the narrow map the old Small-only shaft rule left too few vertical candidates.
        // Normal-family rooms are wide enough for the same fully encased 5-wide shaft too.
        public static bool IsRopeTier(string t) { return IsSmallTier(t) || t == "Normal" || t == "NormalWide" || t == "NormalTall"; }
        public static bool IsMediumTier(string t) { return t == "Normal" || t == "NormalWide" || t == "NormalTall"; }
        public static bool IsLargeTier(string t) { return t == "Large" || t == "XL"; }
        public static string TierLabel(string t)
        {
            switch (t) { case "Small": return "小"; case "SmallWide": return "小·宽"; case "SmallTall": return "小·高"; case "Normal": return "中"; case "NormalWide": return "中·宽"; case "NormalTall": return "中·高"; case "Large": return "大"; case "XL": return "超大"; default: return t ?? ""; }
        }

        sealed class EdgeSpec { public int A, B; public EdgeKind Kind; public bool Vertical; public bool FixedWalk; }

        public static string LastFailure = "";

        // Diagnostic only (Smoke uses it to inspect a candidate that failed a validation).
        public static ArenaPlan GenerateUnchecked(int seed) { return GenerateOnce(seed); }

        public static string LastAttemptSummary = "";
        public static ArenaPlan Generate(int seed) { return Generate(seed, null); }

        public static ArenaPlan Generate(int seed, BlueprintLibrary library)
        {
            // v0.27: XL has no authored template in building_map1/room_blueprints. Generating XL rooms
            // left guaranteed blank rooms (153 in 30 seeds). When a template library is supplied,
            // list only tiers that have at least one template. If 理鱼 later authors an XL room it
            // enters this set automatically and returns to the map.
            HashSet<string> enabledTiers = null;
            if (library != null && library.Templates.Count > 0)
            {
                enabledTiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (BlueprintTemplate tt in library.Templates)
                {
                    string tn = tt.Tier ?? "";
                    if (tn.Length > 0 && tn != "Spawn" && tn != "Lounge") enabledTiers.Add(tn);
                }
            }
            var counts = new Dictionary<string, int>();
            for (int attempt = 0; attempt < 512; attempt++)
            {
                int actual = unchecked(seed + attempt * 7919);
                if (actual < 0) actual = -actual;
                try
                {
                    ArenaPlan p = GenerateOnce(actual, enabledTiers);
                    string why, fail = null;
                    if (!VerifyRules(p, out why)) fail = "rules: " + why;
                    else if (!VerifyReachability(p, out why)) fail = "reach: " + why;
                    else if (!VerifyBalance(p, out why)) fail = "balance: " + why;
                    // Dress the rooms and place loot only after the bare layout has passed geometry checks.
                    // The decor RNG is derived from the winning candidate seed, so it stays deterministic.
                    // v0.7: procedural room dressing is retired. Emptied rooms are the authoring
                    // canvas for 理鱼's building-map save; only the light plan stays.
                    if (fail == null) { ArenaDecor.ApplyLightingOnly(p, new Rng(unchecked(p.Seed * 31 + 0x1D3A5)));
                        if (!VerifyReachability(p, out why)) fail = "light reach: " + why; }
                    if (fail == null && library != null && library.Templates.Count > 0)
                    {
                        // Stamping is try/rollback per room. Protected doorways / rope wells / vent mouths always stay air.
                        BlueprintPlacer.Apply(p, library, new Rng(unchecked(p.Seed * 131 + 0x5A17)));
                        p.BlueprintStampNote = "templatesReady=" + library.Templates.Count + " accepted=" + p.BlueprintUses.Count + " buildings=" + p.BlueprintBuildings.Count + " items=" + p.BlueprintItems.Count + " blueSpawns=" + p.BlueSpawnXs.Count + " redSpawns=" + p.RedSpawnXs.Count;
                        if (!VerifyReachability(p, out why)) fail = "blueprint reach: " + why;
                        else if (!VerifyContent(p, out why)) fail = "blueprint content: " + why;
                    }
                    if (fail == null) { int cc; counts.TryGetValue("__OK__", out cc); counts["__OK__"] = cc + 1; LastAttemptSummary = "attempts=" + (attempt+1) + " ok"; return p; }
                    LastFailure = fail; int c; counts.TryGetValue(fail, out c); counts[fail] = c + 1;
                }
                catch (InvalidOperationException ex) { LastFailure = ex.Message; int c; counts.TryGetValue(ex.Message, out c); counts[ex.Message] = c + 1; }
            }
            var sb = new System.Text.StringBuilder(); foreach (var kv in counts) { if (sb.Length > 0) sb.Append(" | "); sb.Append(kv.Value).Append("x ").Append(kv.Key.Length > 180 ? kv.Key.Substring(0,180) : kv.Key); }
            LastAttemptSummary = "attempts=512 failed: " + sb.ToString();
            throw new InvalidOperationException("Could not build a valid dense arena for this seed; last failure: " + LastFailure + "; " + LastAttemptSummary);
        }

        static ArenaPlan GenerateOnce(int seed, HashSet<string> enabledTiers = null)
        {
            var rng = new Rng(seed);
            var p = new ArenaPlan { Seed = seed, EnabledTiers = enabledTiers };
            ushort[] b = p.Blocks;
            for (int i = 0; i < b.Length; i++) b[i] = InfiniteRock;
            for (int x = 0; x < ArenaPlan.Size; x++) for (int y = 0; y < BottomVoid; y++) b[x * ArenaPlan.Size + y] = Air;

            // Dense, size-biased bands. Row 0 has floor 90 (450 / 5); the old first row remains 120.
            for (int r = 0; r < RowCount; r++)
            {
                List<RoomInfo> band = PlaceBand(p, rng, r);
                if (band.Count < 2) throw new InvalidOperationException("band too sparse");
                p.Bands.Add(band);
            }

            // Spawn altitude = old 450/5 = 90. Outer height = old 128/5 -> 26 (interior 22).
            p.Blue = new RoomInfo { Id = p.Rooms.Count, X0 = 124, Y0 = SpawnFloor - 2, X1 = 220, Y1 = SpawnFloor - 2 + SpawnOuterHeight, Col = -1, Row = -1, Name = "Blue Spawn" };
            p.Rooms.Add(p.Blue); BuildRoom(p, p.Blue);
            p.Red = new RoomInfo { Id = p.Rooms.Count, X0 = 804, Y0 = SpawnFloor - 2, X1 = 900, Y1 = SpawnFloor - 2 + SpawnOuterHeight, Col = -1, Row = -1, Name = "Red Spawn" };
            p.Rooms.Add(p.Red); BuildRoom(p, p.Red);
            p.Hall = new RoomInfo { Id = p.Rooms.Count, X0 = 8, Y0 = 928, X1 = 1016, Y1 = 1016, Col = -1, Row = -1, Name = "Lounge" };
            p.Rooms.Add(p.Hall); BuildRoom(p, p.Hall);

            // Candidate maze graph: adjacent horizontal rooms, wide rope shafts only between Small
            // rooms, and the two team doors. No edge of any kind touches the Lounge.
            var candidates = new List<EdgeSpec>();
            foreach (List<RoomInfo> band in p.Bands)
                for (int i = 0; i + 1 < band.Count; i++)
                    candidates.Add(new EdgeSpec { A = band[i].Id, B = band[i + 1].Id, Kind = EdgeKind.Walk });
            for (int r = 0; r + 1 < RowCount; r++)
                foreach (RoomInfo lower in p.Bands[r])
                {
                    if (!IsRopeTier(lower.Tier)) continue;
                    foreach (RoomInfo upper in p.Bands[r + 1])
                    {
                        if (!IsRopeTier(upper.Tier)) continue;
                        int lo, hi;
                        if (!RopeRange(lower, upper, out lo, out hi)) continue;
                        candidates.Add(new EdgeSpec { A = lower.Id, B = upper.Id, Kind = EdgeKind.Rope, Vertical = true });
                    }
                }
            var teamBand = p.Bands[SpawnBand];
            candidates.Add(new EdgeSpec { A = p.Blue.Id, B = teamBand[0].Id, Kind = EdgeKind.Walk, FixedWalk = true });
            candidates.Add(new EdgeSpec { A = teamBand[teamBand.Count - 1].Id, B = p.Red.Id, Kind = EdgeKind.Walk, FixedWalk = true });

            int nodeCount = p.Rooms.Count - 1; // exclude Lounge
            var adj = new List<int>[nodeCount];
            for (int i = 0; i < nodeCount; i++) adj[i] = new List<int>();
            for (int i = 0; i < candidates.Count; i++) { adj[candidates[i].A].Add(i); adj[candidates[i].B].Add(i); }

            // Randomized depth-first maze. Several trial trees are compared; accept only ones whose
            // Blue->Red room path already contains at least 17 intermediate grid rooms. Among valid
            // trees prefer the one with the most rope shafts.
            List<int> bestSel = null; int bestDist = -1, bestRopes = -1, maxDistSeen = -1, connectedTrees = 0, ropeCand = 0, hCand = 0, maxEdges = 0, bestFull = 999;
            foreach (EdgeSpec ce in candidates) if (ce.Vertical) ropeCand++; else hCand++;
            for (int trial = 0; trial < 256; trial++)
            {
                // Vertical-first randomized Kruskal tree: add as many rope shafts as possible, then
                // close the tree with horizontal links. This gives a dense maze of upward moves while
                // leaving most neighbouring rooms on the same floor without a direct doorway.
                var order = new List<int>(candidates.Count);
                for (int i = 0; i < candidates.Count; i++) if (candidates[i].Vertical) order.Add(i);
                rng.Shuffle(order);
                var rest = new List<int>();
                for (int i = 0; i < candidates.Count; i++) if (!candidates[i].Vertical) rest.Add(i);
                rng.Shuffle(rest);
                order.AddRange(rest);
                var parent = new int[nodeCount]; for (int i = 0; i < nodeCount; i++) parent[i] = i;
                var ropeUsed = new bool[nodeCount]; // v0.4: one vertical shaft per room at most; no stacked shafts through the same Small room.
                var tree = new List<int>();
                foreach (int ei in order)
                {
                    EdgeSpec ce = candidates[ei]; int ra = ce.A, rb = ce.B;
                    while (parent[ra] != ra) ra = parent[ra];
                    while (parent[rb] != rb) rb = parent[rb];
                    if (ra == rb) continue;
                    if (ce.Vertical && (ropeUsed[ce.A] || ropeUsed[ce.B])) continue;
                    parent[ra] = rb; tree.Add(ei);
                    if (ce.Vertical) { ropeUsed[ce.A] = true; ropeUsed[ce.B] = true; }
                    if (tree.Count == nodeCount - 1) break;
                }
                if (tree.Count > maxEdges) maxEdges = tree.Count;
                if (tree.Count != nodeCount - 1) continue; // candidate graph disconnected for this layout
                int fullRows = 0;
                for (int r = 0; r < RowCount; r++)
                {
                    int linked = 0;
                    foreach (int ei in tree) { EdgeSpec tee = candidates[ei]; if (!tee.Vertical && !tee.FixedWalk && p.Rooms[tee.A].Row == r && p.Rooms[tee.B].Row == r) linked++; }
                    if (p.Bands[r].Count >= 2 && linked >= p.Bands[r].Count - 1) fullRows++;
                }
                connectedTrees++;
                int dist = TreeDistance(nodeCount, candidates, tree, p.Blue.Id, p.Red.Id);
                if (dist > maxDistSeen) maxDistSeen = dist;
                int ropes = 0; foreach (int ei in tree) if (candidates[ei].Vertical) ropes++;
                if (dist < MinRouteIntermediateRooms + 1) continue;
                if (bestSel == null || fullRows < bestFull || (fullRows == bestFull && (ropes > bestRopes || (ropes == bestRopes && dist > bestDist)))) { bestFull = fullRows; bestRopes = ropes; bestDist = dist; bestSel = new List<int>(tree); }
            }

            if (bestSel == null) { var bc = new System.Text.StringBuilder(); foreach (var bb in p.Bands) bc.Append(bb.Count).Append(','); throw new InvalidOperationException("no maze tree with long enough Blue-Red route; nodes=" + nodeCount + " connectedTrees=" + connectedTrees + "/256 cand=" + candidates.Count + " hCand=" + hCand + " ropeCand=" + ropeCand + " maxTreeDist=" + maxDistSeen + " bestRopes=" + bestRopes + " bestFull=" + bestFull + " bands=" + bc.ToString()); }
            // Kind mix for horizontal links: ~74% normal Walk, small mandatory minority of low ones.
            var openHoriz = new List<EdgeSpec>();
            foreach (int ei in bestSel) { EdgeSpec ce = candidates[ei]; if (!ce.Vertical && !ce.FixedWalk) openHoriz.Add(ce); }
            rng.Shuffle(openHoriz);
            int nCrawl = Math.Max(1, openHoriz.Count * 6 / 100);
            int nCrouch = Math.Max(1, openHoriz.Count * 11 / 100);
            int nBarbed = Math.Max(1, openHoriz.Count * 7 / 100);
            if (nCrawl + nCrouch + nBarbed > openHoriz.Count) throw new InvalidOperationException("not enough horizontal links for kind mix");
            for (int i = 0; i < openHoriz.Count; i++)
                openHoriz[i].Kind = i < nCrawl ? EdgeKind.Crawl : (i < nCrawl + nCrouch ? EdgeKind.Crouch : (i < nCrawl + nCrouch + nBarbed ? EdgeKind.Barbed : EdgeKind.Walk));

            foreach (int ei in bestSel)
            {
                EdgeSpec ce = candidates[ei]; if (ce.Vertical) continue;
                int h = ce.Kind == EdgeKind.Crouch ? CrouchHeight : (ce.Kind == EdgeKind.Crawl ? CrawlHeight : rng.Range(WalkMinHeight, WalkMaxHeight + 1));
                CarveHorizontal(p, p.Rooms[ce.A], p.Rooms[ce.B], ce.Kind, h);
            }
            foreach (int ei in bestSel)
            {
                EdgeSpec ce = candidates[ei]; if (!ce.Vertical) continue;
                if (!TryAddRope(p, rng, p.Rooms[ce.A], p.Rooms[ce.B])) throw new InvalidOperationException("selected rope shaft had no free slot");
            }

            // Low ducts can turn/branch vertically. Every branch throat is 4 wide. Do not accept a
            // vent if its extra room-graph edges would break the minimum route-length invariant.
            int ventGoal = rng.Range(2, 5);
            var low = new List<int>();
            for (int i = 0; i < p.Links.Count; i++) if (p.Links[i].Kind == EdgeKind.Crouch || p.Links[i].Kind == EdgeKind.Crawl) low.Add(i);
            rng.Shuffle(low);
            for (int pass = 0; pass < 2 && p.Vents.Count < ventGoal && low.Count > 0; pass++)
                foreach (int idx in low)
                {
                    if (p.Vents.Count >= ventGoal) break;
                    TryAddVentBranch(p, rng, idx);
                }
            if (p.Vents.Count == 0) throw new InvalidOperationException("no vent branch");

            int finalDist = ShortestRoomPathEdges(p);
            if (finalDist < MinRouteIntermediateRooms + 1) throw new InvalidOperationException("vents broke route length: " + finalDist);

            // Geometry-only prototype: no loot, no room decoration.
            return p;
        }

        static RoomInfo NewRoom(RoomInfo anchorTemplate, int x0, int y0, TierDef t, int row)
        {
            return new RoomInfo { X0 = x0, Y0 = y0, X1 = x0 + t.OuterW, Y1 = y0 + t.OuterH, Row = row, Tier = t.Name };
        }

        static List<RoomInfo> PlaceBand(ArenaPlan p, Rng rng, int r)
        {
            var band = new List<RoomInfo>();
            int F = RowFloor[r];
            int maxOuter = (r + 1 < RowCount ? RowFloor[r + 1] - 2 : RoomTopLimit) - (F - 2);
            var allowed = new List<int>();
            for (int i = 0; i < Tiers.Length; i++)
                if (Tiers[i].OuterH <= maxOuter && (p.EnabledTiers == null || p.EnabledTiers.Contains(Tiers[i].Name))) allowed.Add(i);
            if (allowed.Count == 0) throw new InvalidOperationException("no template-backed tier fits band; maxOuter=" + maxOuter);

            // v0.23 uniform bands: reserve one of all eight size classes in every band,
            // then add weighted extras until no more room fits. All gaps stay 10..24 tiles.
            int leftX = ZoneLeft + 4, rightEdge = ZoneRight - 4, span = rightEdge - leftX;
            var seq = new List<int>();
            foreach (int ai in allowed) seq.Add(ai);
            // v0.27: when filtered tiers drop XL, each band would have only ONE mandatory Large room.
            // VerifyBalance requires big rooms on both sides (and a 1/0 side split can never pass).
            // Reserve a second Large room so the two big rooms can land opposite sides as before.
            if (p.EnabledTiers != null)
            {
                int largeIdx = -1, bigAllowed = 0;
                for (int ai = 0; ai < allowed.Count; ai++) if (IsLargeTier(Tiers[allowed[ai]].Name)) { bigAllowed++; if (Tiers[allowed[ai]].Name == "Large") largeIdx = allowed[ai]; }
                if (bigAllowed == 1 && largeIdx >= 0) seq.Add(largeIdx);
            }
            rng.Shuffle(seq);
            // v0.27: when filtering removed XL there are exactly two Large slots per band.
            // Guarantee they are on opposite sides by placing one Large at each edge; the
            // shuffle still randomizes the whole middle and the order is re-shuffled each attempt.
            // (Retry-only balance passed <50% of attempts; seed14 exhausted all 512.)
            if (p.EnabledTiers != null)
            {
                int firstBig = -1;
                for (int i = 0; i < seq.Count; i++) if (IsLargeTier(Tiers[seq[i]].Name)) { firstBig = i; break; }
                if (firstBig >= 0 && firstBig != 0) { int tmp = seq[0]; seq[0] = seq[firstBig]; seq[firstBig] = tmp; }
                int lastBig = -1;
                for (int i = seq.Count - 1; i >= 1; i--) if (IsLargeTier(Tiers[seq[i]].Name)) { lastBig = i; break; }
                if (lastBig >= 1 && lastBig != seq.Count - 1) { int tmp = seq[seq.Count - 1]; seq[seq.Count - 1] = seq[lastBig]; seq[lastBig] = tmp; }
            }
            int usedW = 0; foreach (int ti in seq) usedW += Tiers[ti].OuterW;
            while (true)
            {
                int extraBudget = span - usedW - (seq.Count - 1) * GapMin;
                var fits = new List<int>();
                foreach (int ai in allowed) if (Tiers[ai].OuterW + GapMin <= extraBudget) fits.Add(ai);
                if (fits.Count == 0) break;
                int pick = PickTier(rng, fits);
                seq.Add(pick); usedW += Tiers[pick].OuterW;
            }
            // v0.5 balance: the first five mandatory tiers used to stay on the left, while
            // weighted extras (mostly Small) piled up on the right. Shuffle the COMPLETE tier
            // multiset so there is no systematic side bias; the graph checks reject bad layouts.
            rng.Shuffle(seq);
            int n = seq.Count;
            int extra = span - usedW - (n - 1) * GapMin;
            if (extra < 0) throw new InvalidOperationException("band width overflow");
            var gaps = new int[n - 1]; for (int i = 0; i < gaps.Length; i++) gaps[i] = GapMin;
            int minCapacity = gaps.Length * (GapMax - GapMin);
            if (extra > minCapacity) throw new InvalidOperationException("band leaves too much unused width for normal gaps");
            // Spread the leftover evenly instead of dumping it into random gaps.
            var gapOrder = new int[gaps.Length]; for (int i = 0; i < gapOrder.Length; i++) gapOrder[i] = i;
            rng.Shuffle(gapOrder);
            for (int i = 0; i < extra; i++) gaps[gapOrder[i % gaps.Length]]++;
            int x = leftX;
            for (int i = 0; i < seq.Count; i++)
            {
                TierDef t = Tiers[seq[i]];
                band.Add(NewRoom(null, x, F - 2, t, r));
                x += t.OuterW; if (i < gaps.Length) x += gaps[i];
            }
            if (x != rightEdge) throw new InvalidOperationException("band did not end at right anchor: " + x);
            for (int i = 0; i < band.Count; i++)
            {
                RoomInfo rm = band[i];
                rm.Id = p.Rooms.Count; rm.Col = i; rm.Name = rm.Tier + "_R" + r + "C" + i; rm.Theme = "";
                p.Rooms.Add(rm); BuildRoom(p, rm);
            }
            return band;
        }
        static int PickTier(Rng rng, List<int> allowed)
        {
            int total = 0; foreach (int ai in allowed) total += TierWeights[ai];
            int roll = rng.Next(total);
            foreach (int ai in allowed) { roll -= TierWeights[ai]; if (roll < 0) return ai; }
            return allowed[allowed.Count - 1];
        }

        static int TreeDistance(int n, List<EdgeSpec> edges, List<int> tree, int from, int to)
        {
            var adj = new List<int>[n]; for (int i = 0; i < n; i++) adj[i] = new List<int>();
            foreach (int ei in tree) { EdgeSpec e = edges[ei]; adj[e.A].Add(e.B); adj[e.B].Add(e.A); }
            var d = new int[n]; for (int i = 0; i < n; i++) d[i] = -1;
            var q = new Queue<int>(); d[from] = 0; q.Enqueue(from);
            while (q.Count > 0) { int c = q.Dequeue(); foreach (int nx in adj[c]) if (d[nx] < 0) { d[nx] = d[c] + 1; q.Enqueue(nx); } }
            return d[to];
        }

        static void BuildRoom(ArenaPlan p, RoomInfo rm)
        {
            for (int x = rm.X0; x < rm.X1; x++) for (int y = rm.Y0; y < rm.Y1; y++)
            {
                int d = Math.Min(Math.Min(x - rm.X0, rm.X1 - 1 - x), Math.Min(y - rm.Y0, rm.Y1 - 1 - y));
                p.Blocks[x * ArenaPlan.Size + y] = d == 0 ? Steel : (d == 1 ? Alloy : Air);
            }
        }

        // Horizontal corridor with a 2-layer metal envelope on top AND bottom for the whole run.
        static void CarveHorizontal(ArenaPlan p, RoomInfo aa, RoomInfo bb, EdgeKind kind, int h)
        {
            RoomInfo a = aa, b = bb;
            if (a.X0 > b.X0) { RoomInfo t = a; a = b; b = t; }
            if (a.Floor != b.Floor) throw new InvalidOperationException("floors differ");
            int xmin = a.X1 - 2, xmax = b.X0 + 1, F = a.Floor;
            int len = xmax - xmin + 1;
            if (kind != EdgeKind.Rope && h > 3 && len > MaxCorridorLength) throw new InvalidOperationException("corridor too long");
            if (kind == EdgeKind.Walk && h < WalkMinHeight) throw new InvalidOperationException("walk clearance under 8");
            if (kind == EdgeKind.Barbed && h < WalkMinHeight) throw new InvalidOperationException("barbed clearance under 8");
            for (int x = xmin; x <= xmax; x++)
            {
                for (int y = F; y < F + h; y++) p.Blocks[x * ArenaPlan.Size + y] = Air;
                p.Blocks[x * ArenaPlan.Size + F - 1] = Alloy;
                p.Blocks[x * ArenaPlan.Size + F - 2] = Steel;
                p.Blocks[x * ArenaPlan.Size + F + h] = Alloy;
                p.Blocks[x * ArenaPlan.Size + F + h + 1] = Steel;
            }
            var li = new LinkInfo { A = a.Id, B = b.Id, Kind = kind, XMin = xmin, XMax = xmax, Y = F, Height = h };
            p.Links.Add(li);
            if (kind == EdgeKind.Barbed)
            {
                int idx = p.Links.Count - 1;
                // WorldGeneration.DistributeEntities instantiates barbedwirefence 4.8 tiles above the floor raycast hit.
                p.Fences.Add(new FenceInfo { X = (xmin + xmax + 1) * 0.5f - 512f, Y = F - 512f + 4.8f, LinkIndex = idx, BlockX = (xmin + xmax + 1) / 2, BlockY = F - 1 });
            }
        }

        static bool ShaftSlotFree(ArenaPlan p, int xs, int w, int y0, int y1)
        {
            foreach (RopeInfo r in p.Ropes)
            {
                if (y1 <= r.YMin || y0 >= r.YMax) continue;
                if (xs < r.XMin + r.Width + 2 && xs + w + 2 > r.XMin) return false;
            }
            return true;
        }

        static bool RopeRange(RoomInfo lower, RoomInfo upper, out int lo, out int hi)
        {
            lo = 0; hi = -1;
            if (!IsRopeTier(lower.Tier) || !IsRopeTier(upper.Tier)) return false;
            if (upper.Row != lower.Row + 1) return false;
            // Full 2-layer envelope stays inside BOTH Small interiors: steel at xs-2 and xs+w+1.
            lo = Math.Max(lower.IX0 + 2, upper.IX0 + 2);
            hi = Math.Min(lower.IX1 - RopeWidth - 2, upper.IX1 - RopeWidth - 2);
            return hi >= lo;
        }

        static bool TryAddRope(ArenaPlan p, Rng rng, RoomInfo lower, RoomInfo upper)
        {
            int lo, hi; if (!RopeRange(lower, upper, out lo, out hi)) return false;
            var slots = new List<int>();
            for (int xs = lo; xs <= hi; xs++) if (ShaftSlotFree(p, xs, RopeWidth, lower.Floor, upper.Floor)) slots.Add(xs);
            if (slots.Count == 0) return false;
            rng.Shuffle(slots);
            CarveRope(p, lower, upper, slots[0], RopeWidth);
            return true;
        }

        static void CarveRope(ArenaPlan p, RoomInfo lower, RoomInfo upper, int xs, int w)
        {
            int lowerF = lower.Floor, upperF = upper.Floor;
            for (int y = lowerF; y < upperF; y++)
            {
                for (int x = xs; x < xs + w; x++) p.Blocks[x * ArenaPlan.Size + y] = Air;
                if (y < lowerF + RopeDoorHeight) continue; // wide walk-in opening at the bottom; do not cut the room in two
                p.Blocks[(xs - 1) * ArenaPlan.Size + y] = Alloy;
                p.Blocks[(xs - 2) * ArenaPlan.Size + y] = Steel;
                p.Blocks[(xs + w) * ArenaPlan.Size + y] = Alloy;
                p.Blocks[(xs + w + 1) * ArenaPlan.Size + y] = Steel;
            }
            var rr = new RopeInfo { LowerRoom = lower.Id, UpperRoom = upper.Id, X = xs + w * 0.5f - 512f, YBottom = lowerF - 512f, YTop = upperF - 512f + 2f, XMin = xs, Width = w, YMin = lowerF, YMax = upperF };
            p.Ropes.Add(rr);
            p.Links.Add(new LinkInfo { A = lower.Id, B = upper.Id, Kind = EdgeKind.Rope, XMin = xs, XMax = xs + w - 1, Y = lowerF, Height = upperF - lowerF });
        }

        // A low duct can bend/branch and ignore the Walk 130-tile cap. The vertical throat is always
        // 4 wide: from a 4-high crouch duct it is a same-width T; from a 2-high crawl duct the top
        // two rows of the junction are widened to 4 and get a fresh 2-layer side casing.
        static bool TryAddVentBranch(ArenaPlan p, Rng rng, int linkIndex)
        {
            LinkInfo li = p.Links[linkIndex];
            if (li.Kind != EdgeKind.Crouch && li.Kind != EdgeKind.Crawl) return false;
            RoomInfo left = p.Rooms[li.A], right = p.Rooms[li.B];
            int w = VentWidth;
            int minX = left.X1 + 2, maxX = right.X0 - w - 2;
            if (maxX < minX) return false;
            int yCasing = li.Y + li.Height;
            int span = maxX - minX + 1, offset = rng.Next(span);
            for (int k = 0; k < span; k++)
            {
                int x = minX + (offset + k) % span;
                RoomInfo target = null; bool partial = false;
                for (int rr = left.Row + 1; rr < RowCount && target == null && !partial; rr++)
                {
                    foreach (RoomInfo r2 in p.Bands[rr])
                    {
                        if (x < r2.IX1 && x + w > r2.IX0)
                        {
                            if (r2.IX0 <= x && x + w <= r2.IX1) target = r2;
                            else partial = true;
                            break;
                        }
                    }
                }
                if (target == null || partial) continue;
                if (!IsSmallTier(target.Tier)) continue; // every vertical run ends only in a Small-family room
                if (!VentStripClear(p, x, w, yCasing, target.Floor, target)) continue;
                var trial = new VentInfo { RootLink = linkIndex, TargetRoom = target.Id, XMin = x, XMax = x + w - 1, YMin = li.Y, YMax = target.Floor, Width = w };
                p.Vents.Add(trial);
                if (ShortestRoomPathEdges(p) < MinRouteIntermediateRooms + 1) { p.Vents.RemoveAt(p.Vents.Count - 1); continue; }
                for (int y = yCasing; y < target.Floor; y++)
                {
                    for (int ix = x; ix < x + w; ix++) p.Blocks[ix * ArenaPlan.Size + y] = Air;
                    p.Blocks[(x - 1) * ArenaPlan.Size + y] = Alloy;
                    p.Blocks[(x - 2) * ArenaPlan.Size + y] = Steel;
                    p.Blocks[(x + w) * ArenaPlan.Size + y] = Alloy;
                    p.Blocks[(x + w + 1) * ArenaPlan.Size + y] = Steel;
                }
                return true;
            }
            return false;
        }

        static bool VentStripClear(ArenaPlan p, int x, int w, int y0, int y1, RoomInfo target)
        {
            // The strip may only pass through untouched InfiniteRock plus the root corridor's own
            // roof (two rows) and the target room's own floor shell (two rows). Anything else would
            // overwrite an existing rope/vent/corridor casing or punch through another room's wall.
            for (int y = y0; y < y1; y++) for (int xx = x - 2; xx <= x + w + 1; xx++)
            {
                ushort v = p.Blocks[xx * ArenaPlan.Size + y];
                bool ok;
                if (y == y0) ok = v == Alloy;
                else if (y == y0 + 1) ok = v == Steel;
                else if (y == target.Y0) ok = v == Steel;
                else if (y == target.Y0 + 1) ok = v == Alloy;
                else ok = v == InfiniteRock;
                if (!ok) return false;
            }
            return true;
        }

        // Room-level shortest path counting rope links, corridor links, and vent junctions as
        // adjacency. A vent joins its target to BOTH ends of its root corridor (true T junction).
        public static int ShortestRoomPathEdges(ArenaPlan p)
        {
            int n = p.Rooms.Count;
            var adj = new List<int>[n]; for (int i = 0; i < n; i++) adj[i] = new List<int>();
            foreach (LinkInfo l in p.Links)
            {
                adj[l.A].Add(l.B); adj[l.B].Add(l.A);
            }
            foreach (VentInfo v in p.Vents)
            {
                LinkInfo root = p.Links[v.RootLink];
                adj[v.TargetRoom].Add(root.A); adj[root.A].Add(v.TargetRoom);
                adj[v.TargetRoom].Add(root.B); adj[root.B].Add(v.TargetRoom);
            }
            var d = new int[n]; for (int i = 0; i < n; i++) d[i] = -1;
            var q = new Queue<int>(); d[p.Blue.Id] = 0; q.Enqueue(p.Blue.Id);
            while (q.Count > 0) { int c = q.Dequeue(); foreach (int nx in adj[c]) if (d[nx] < 0) { d[nx] = d[c] + 1; q.Enqueue(nx); } }
            return d[p.Red.Id];
        }

        public static bool VerifyRules(ArenaPlan p, out string detail)
        {
            detail = "";
            int gridCount = p.Rooms.Count - 3;
            if (gridCount < 20) { detail = "too few rooms"; return false; }
            for (int i = 0; i < gridCount; i++)
            {
                RoomInfo r = p.Rooms[i];
                int outerH = r.Y1 - r.Y0, innerH = r.Height;
                if (outerH > MaxRoomOuterHeight) { detail = "room outer height >80: " + r.Name; return false; }
                if (innerH < MinRoomInnerHeight) { detail = "room inner height <20: " + r.Name; return false; }
                if (r.X0 < ZoneLeft || r.X1 > ZoneRight || r.Y1 > RoomTopLimit) { detail = "grid room outside central zone: " + r.Name; return false; }
                for (int j = i + 1; j < p.Rooms.Count; j++)
                {
                    RoomInfo s = p.Rooms[j];
                    if (r.X0 < s.X1 && s.X0 < r.X1 && r.Y0 < s.Y1 && s.Y0 < r.Y1) { detail = "rooms overlap: " + r.Name + " / " + s.Name; return false; }
                }
            }
            int walk = 0, crouch = 0, crawl = 0, barbed = 0, rope = 0, horiz = 0, maxWalkLen = 0;
            var ropeDeg = new int[p.Rooms.Count];
            foreach (LinkInfo l in p.Links)
            {
                if (l.Kind == EdgeKind.Rope)
                {
                    rope++;
                    RoomInfo la = p.Rooms[l.A], lb = p.Rooms[l.B];
                    if (!IsRopeTier(la.Tier) || !IsRopeTier(lb.Tier)) { detail = "rope touches unsupported tier: " + l.A + "/" + l.B; return false; }
                    if (l.A == p.Hall.Id || l.B == p.Hall.Id) { detail = "lounge linked by rope"; return false; }
                    if (l.XMax - l.XMin + 1 != RopeWidth) { detail = "rope shaft width not " + RopeWidth + ": " + (l.XMax - l.XMin + 1); return false; }
                    ropeDeg[l.A]++; ropeDeg[l.B]++;
                    continue;
                }
                if (l.A == p.Hall.Id || l.B == p.Hall.Id) { detail = "lounge linked by corridor"; return false; }
                horiz++;
                int len = l.XMax - l.XMin + 1;
                if (l.Kind == EdgeKind.Walk)
                {
                    walk++; maxWalkLen = Math.Max(maxWalkLen, len); if (len > MaxCorridorLength) { detail = "walk corridor above130: " + len; return false; }
                    if (l.Height < WalkMinHeight) { detail = "normal corridor below8: " + len; return false; }
                }
                else if (l.Kind == EdgeKind.Barbed)
                {
                    barbed++; maxWalkLen = Math.Max(maxWalkLen, len); if (len > MaxCorridorLength) { detail = "barbed corridor above130: " + len; return false; }
                    if (l.Height < WalkMinHeight) { detail = "barbed corridor below8: " + len; return false; }
                }
                else if (l.Kind == EdgeKind.Crouch)
                {
                    crouch++; if (l.Height != CrouchHeight) { detail = "crouch clearance not4: " + l.Height; return false; }
                    if (len > MaxCorridorLength) { detail = "4-high crouch corridor above130: " + len; return false; }
                }
                else if (l.Kind == EdgeKind.Crawl)
                {
                    crawl++; if (l.Height != CrawlHeight) { detail = "crawl clearance not2: " + l.Height; return false; }
                    // 2-high crawl ducts are <=3 high and therefore exempt from the 130 corridor cap.
                }
                if (l.Height == 1) { detail = "1-high clearance is forbidden"; return false; }
            }
            int ropeMaxDeg = 0; for (int i = 0; i < ropeDeg.Length; i++) { if (ropeDeg[i] > ropeMaxDeg) ropeMaxDeg = ropeDeg[i]; if (ropeDeg[i] > 1) { detail = "adjacent/stacked rope shafts on one room: " + p.Rooms[i].Name + " degree=" + ropeDeg[i]; return false; } }
            if (p.Bands.Count != RowCount) { detail = "band count not " + RowCount; return false; }
            int fullBands = 0;
            for (int r = 0; r < p.Bands.Count; r++)
            {
                List<RoomInfo> band = p.Bands[r];
                for (int ti = 0; ti < Tiers.Length; ti++)
                {
                    if (p.EnabledTiers != null && !p.EnabledTiers.Contains(Tiers[ti].Name)) continue;
                    bool has = false; foreach (RoomInfo rv in band) if (rv.Tier == Tiers[ti].Name) { has = true; break; }
                    if (!has) { detail = "floor " + r + " lacks tier " + Tiers[ti].Name; return false; }
                }
                int linked = 0;
                foreach (LinkInfo l in p.Links)
                    if (l.Kind != EdgeKind.Rope && p.Rooms[l.A].Row == r && p.Rooms[l.B].Row == r) linked++;
                if (band.Count >= 2 && linked >= band.Count - 1) fullBands++;
            }
            if (fullBands > 1) { detail = "too many fully horizontal bands: " + fullBands; return false; }
            if (horiz == 0) { detail = "no horizontal corridor"; return false; }
            if (crouch < 1 || crawl < 1 || barbed < 1) { detail = "missing crouch/crawl/barbed variety"; return false; }
            if (walk * 100 < horiz * 65) { detail = "normal Walk share below65%: " + walk + "/" + horiz; return false; }
            if ((crouch + crawl) * 100 > horiz * 20) { detail = "low crouch+crawl share above20%: " + (crouch + crawl) + "/" + horiz; return false; }
            if (p.Vents.Count == 0) { detail = "no bent/branching low vent"; return false; }
            foreach (VentInfo v in p.Vents)
            {
                if (v.Width != VentWidth) { detail = "vent throat not3 wide: " + v.Width; return false; }
                // Width<=3 ducts (including these vent branches) are exempt from the corridor length cap.
                if (v.TargetRoom == p.Hall.Id) { detail = "lounge has a vent"; return false; }
                if (!IsSmallTier(p.Rooms[v.TargetRoom].Tier)) { detail = "vent branch enters non-Small room: " + p.Rooms[v.TargetRoom].Name; return false; }
            }
            int dist = ShortestRoomPathEdges(p);
            if (dist < 0) { detail = "red spawn unreachable in room graph"; return false; }
            int intermediate = dist - 1;
            if (intermediate < MinRouteIntermediateRooms) { detail = "spawn-room route too short: intermediate rooms=" + intermediate + " (<" + MinRouteIntermediateRooms + ")"; return false; }
            int walkShare = walk * 100 / horiz, lowShare = (crouch + crawl) * 100 / horiz;
            detail = "gridRoom=" + gridCount + " routeIntermediateRooms=" + intermediate + " routeRooms=" + (dist + 1) + " horiz=" + horiz + " walkShare=" + walkShare + "% lowShare=" + lowShare + "% maxWalkLen=" + maxWalkLen + " ropes=" + rope + " ropeMaxDeg=" + ropeMaxDeg;
            return true;
        }


        // v0.5 fairness guard: full-sequence shuffling removes the old structural side bias;
        // this guard additionally prevents a lucky shuffle from putting all large rooms on one
        // side or concentrating the rope shafts on one half of the map.
        public static bool VerifyBalance(ArenaPlan p, out string detail)
        {
            detail = "";
            int globalL = 0, globalR = 0;
            for (int r = 0; r < p.Bands.Count; r++)
            {
                int lb = 0, rb = 0, lw = 0, rw = 0;
                foreach (RoomInfo rm in p.Bands[r])
                {
                    bool left = (rm.IX0 + rm.IX1) / 2 < 512;
                    if (left) { lw += rm.Width; if (IsLargeTier(rm.Tier)) lb++; }
                    else { rw += rm.Width; if (IsLargeTier(rm.Tier)) rb++; }
                }
                if (lb == 0 || rb == 0) { detail = "band " + r + " has all big rooms on one side (" + lb + "/" + rb + ")"; return false; }
                if (Math.Abs(lw - rw) * 100 > (lw + rw) * 35) { detail = "band " + r + " width balance " + lw + "/" + rw; return false; }
                globalL += lw; globalR += rw;
            }
            if (Math.Abs(globalL - globalR) * 100 > (globalL + globalR) * 15) { detail = "global width balance " + globalL + "/" + globalR; return false; }
            int rl = 0, rr = 0;
            foreach (RopeInfo rope in p.Ropes) { if (rope.XMin + rope.Width / 2 < 512) rl++; else rr++; }
            if (rl == 0 || rr == 0 || Math.Min(rl, rr) * 100 < (rl + rr) * 25) { detail = "rope balance L/R " + rl + "/" + rr; return false; }
            detail = "balance L/R width=" + globalL + "/" + globalR + " ropes=" + rl + "/" + rr;
            return true;
        }

        // v0.21 light rule: automatic lighting exists ONLY along walk-through links.
        // Rooms (grid + spawns + lounge) are authored by hand and must have no auto 'lamp'.
        public static bool VerifyContent(ArenaPlan p, out string detail)
        {
            detail = "";
            int corridorLamps = 0;
            foreach (LootInfo e in p.Loot)
            {
                if (e.Prefab != "lifepodlight") { detail = "unexpected automatic entity: " + e.Prefab; return false; }
                if (e.Tag == "lamp") { detail = "automatic room lamp is forbidden: " + e.X + "," + e.Y; return false; }
                if (e.Tag != "corridor_lamp") { detail = "unexpected lamp tag: " + e.Tag; return false; }
                corridorLamps++;
                int lx = (int)Math.Floor(e.X + 512f), ly = (int)Math.Floor(e.Y + 512f);
                if (lx < 0 || ly < 0 || lx >= ArenaPlan.Size || ly >= ArenaPlan.Size || p.Blocks[lx * ArenaPlan.Size + ly] != Air) { detail = "lamp embedded in solid at " + lx + "," + ly; return false; }
            }
            int expected = 0;
            foreach (LinkInfo li in p.Links)
            {
                if (li.Kind == EdgeKind.Rope) continue;
                int need = Math.Max(1, (li.XMax - li.XMin + 1) / 32);
                expected += need;
                int got = 0;
                foreach (LootInfo e in p.Loot) if (e.Tag == "corridor_lamp" && e.X + 512f >= li.XMin && e.X + 512f < li.XMax + 1) got++;
                if (got < need) { detail = "corridor lamp missing at " + li.XMin + "," + li.Y + " have " + got + "/" + need; return false; }
            }
            if (corridorLamps != expected) { detail = "corridor lamps " + corridorLamps + " != expected " + expected; return false; }
            foreach (BlueprintPlacement u in p.BlueprintUses)
            {
                if (u.BlocksApplied + u.Buildings + u.Items == 0) { detail = "empty blueprint use for " + u.RoomName; return false; }
                // v0.27: optimizer picks the highest-retained template, but SmallWide has only S5.
                // When a generated rope shaft crosses S5's x=10 pillar its retained content can drop
                // to 20-33%. Reject that plan and let Generate try its next actual seed instead of
                // shipping a near-empty room.
                if (u.KeptPercent < 60f) { detail = "blueprint retention below 60% for " + u.RoomName + " (" + u.Template + " " + u.KeptPercent.ToString("0.0") + "%)"; return false; }
            }
            if (p.BlueprintUses.Count > 0)
            {
                var dressed = new HashSet<int>();
                foreach (BlueprintPlacement u in p.BlueprintUses) dressed.Add(u.RoomId);
                for (int i = 0; i < p.Rooms.Count - 3; i++) if (!dressed.Contains(p.Rooms[i].Id)) { detail = "room without blueprint: " + p.Rooms[i].Name; return false; }
                if (p.Blue != null && !dressed.Contains(p.Blue.Id)) { detail = "blueprint missing for BlueSpawn"; return false; }
                if (p.Red != null && !dressed.Contains(p.Red.Id)) { detail = "blueprint missing for RedSpawn"; return false; }
                // v0.27.4: when the library supplies a lounge template, the hall must also be stamped.
                if (p.Hall != null && p.HasLoungeBlueprint && !dressed.Contains(p.Hall.Id)) { detail = "blueprint missing for AuthorLounge"; return false; }
            }
            foreach (BlueprintBuilding b in p.BlueprintBuildings)
            {
                if (string.IsNullOrEmpty(b.id) || float.IsNaN(b.x) || float.IsNaN(b.y)) { detail = "bad blueprint building"; return false; }
                if (b.blockX.HasValue && (b.blockX.Value < 0 || b.blockX.Value >= ArenaPlan.Size)) { detail = "blueprint anchor X out of range " + b.id; return false; }
                if (b.blockY.HasValue && (b.blockY.Value < 0 || b.blockY.Value >= ArenaPlan.Size)) { detail = "blueprint anchor Y out of range " + b.id; return false; }
            }
            foreach (BlueprintItem it in p.BlueprintItems) if (string.IsNullOrEmpty(it.id) || float.IsNaN(it.x) || float.IsNaN(it.y)) { detail = "bad blueprint item"; return false; }
            detail = "content: automatic room lamps=0; corridor lamps=" + corridorLamps + "/" + expected + "; blueprintRooms=" + p.BlueprintUses.Count + " blueprintBuildings=" + p.BlueprintBuildings.Count + " blueprintItems=" + p.BlueprintItems.Count;
            return true;
        }



        public static bool VerifyReachability(ArenaPlan p, out string detail)
        {
            detail = "";
            // Safety invariant for decorated maps: no hard block may occupy the bottom 8-tile walking lane.
            // Only Air or breakable scenery (wood/leaves/glass/rubber etc.) is allowed there.
            // The authored-building-map templates can legitimately contain hard furniture in the lower
            // 8 tiles (=player height 4). Once any template has been stamped, rely on the actual BFS and
            // mouth checks below rather than the old empty-room lane invariant.
            if (p.BlueprintUses.Count == 0)
            {
                int gridCountForLane = p.Rooms.Count - 3;
                for (int ri = 0; ri < gridCountForLane; ri++)
                {
                    RoomInfo rr = p.Rooms[ri];
                    for (int x = rr.IX0; x < rr.IX1; x++) for (int y = rr.Floor; y < rr.Floor + 8; y++)
                    {
                        ushort lb = p.Blocks[x * ArenaPlan.Size + y];
                        if (lb != Air && !ArenaDecor.IsBreakable(lb)) { detail = "hard decor in walking lane: " + rr.Name + " at " + x + "," + y; return false; }
                    }
                }
            }
            int n = ArenaPlan.Size * ArenaPlan.Size;
            bool[] seen = new bool[n];
            int[] q = new int[n];
            int head = 0, tail = 0;
            int sx = p.Blue.IX0 + 10, sy = p.Blue.Floor;
            int start = sx * ArenaPlan.Size + sy;
            if (p.Blocks[start] != Air) { detail = "blue spawn tile is blocked"; return false; }
            seen[start] = true; q[tail++] = start;
            while (head < tail)
            {
                int cur = q[head++]; int x = cur / ArenaPlan.Size, y = cur % ArenaPlan.Size;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : (k == 1 ? -1 : 0));
                    int ny = y + (k == 2 ? 1 : (k == 3 ? -1 : 0));
                    if (nx < 0 || ny < 0 || nx >= ArenaPlan.Size || ny >= ArenaPlan.Size) continue;
                    int ni = nx * ArenaPlan.Size + ny;
                    ushort bt = p.Blocks[ni];
                    if (seen[ni] || (bt != Air && !ArenaDecor.IsBreakable(bt))) continue;
                    seen[ni] = true; q[tail++] = ni;
                }
            }
            foreach (RoomInfo rm in p.Rooms)
            {
                if (rm.Id == p.Hall.Id) continue;
                int count = 0;
                for (int x = rm.IX0; x < rm.IX1; x++) for (int y = rm.Floor; y < rm.IY1; y++) if (seen[x * ArenaPlan.Size + y]) count++;
                if (count < 4 || count < (rm.Width * rm.Height) / 2) { detail = "room " + rm.Name + " unreachable (air cells " + count + ")"; return false; }
            }
            int hallSeen = 0;
            for (int x = p.Hall.IX0; x < p.Hall.IX1; x++) for (int y = p.Hall.Floor; y < p.Hall.IY1; y++) if (seen[x * ArenaPlan.Size + y]) hallSeen++;
            if (hallSeen != 0) { detail = "lounge is connected to the arena (" + hallSeen + " reachable interior cells)"; return false; }
            for (int x = 0; x < ArenaPlan.Size; x++) if (seen[x * ArenaPlan.Size]) { detail = "bottom void leaked into the arena"; return false; }
            // A room "being reachable" is not enough: every actual doorway mouth, rope bottom/top and
            // vent mouth must be reachable from Blue. Templates must never seal any of those openings.
            foreach (LinkInfo li in p.Links)
            {
                if (li.Kind == EdgeKind.Rope) continue;
                int mh = li.Y + Math.Min(li.Height - 1, li.Height / 2);
                if (li.XMin - 1 >= 0 && !seen[(li.XMin - 1) * ArenaPlan.Size + mh]) { detail = "left doorway mouth unreachable at " + (li.XMin - 1) + "," + mh; return false; }
                if (li.XMax + 1 < ArenaPlan.Size && !seen[(li.XMax + 1) * ArenaPlan.Size + mh]) { detail = "right doorway mouth unreachable at " + (li.XMax + 1) + "," + mh; return false; }
            }
            foreach (RopeInfo rr in p.Ropes)
            {
                int cx = rr.XMin + rr.Width / 2;
                if (!seen[cx * ArenaPlan.Size + rr.YMin]) { detail = "rope foot unreachable: " + rr.LowerRoom + " at " + cx + "," + rr.YMin; return false; }
                if (!seen[cx * ArenaPlan.Size + rr.YMax]) { detail = "rope top unreachable: " + rr.UpperRoom + " at " + cx + "," + rr.YMax; return false; }
            }
            foreach (VentInfo v in p.Vents)
            {
                int vx = v.XMin + v.Width / 2;
                if (!seen[vx * ArenaPlan.Size + v.YMax]) { detail = "vent mouth unreachable: " + v.TargetRoom + " at " + vx + "," + v.YMax; return false; }
            }
            detail = "all " + (p.Rooms.Count - 4) + " grid rooms + both spawns reachable, every link/rope/vent mouth reachable, lounge 0 cells" + (p.BlueprintUses.Count > 0 ? "; templates=" + p.BlueprintUses.Count : "");
            return true;
        }

        public static string Describe(ArenaPlan p)
        {
            int w = 0, c = 0, cr = 0, barb = 0, rope = 0, horiz = 0, minH = 999, maxH = 0, minW = 999, maxW = 0, minWalkLen = 999, maxWalkLen = 0, longCorr = 0;
            foreach (LinkInfo l in p.Links)
            {
                if (l.Kind == EdgeKind.Walk) w++; else if (l.Kind == EdgeKind.Crouch) c++; else if (l.Kind == EdgeKind.Crawl) cr++; else if (l.Kind == EdgeKind.Barbed) barb++; else rope++;
                if (l.Kind != EdgeKind.Rope)
                {
                    horiz++; int len = l.XMax - l.XMin + 1;
                    if (l.Kind != EdgeKind.Crawl) { minWalkLen = Math.Min(minWalkLen, len); maxWalkLen = Math.Max(maxWalkLen, len); if (len > 80) longCorr++; }
                }
            }
            int gc = p.Rooms.Count - 3;
            for (int i = 0; i < gc; i++) { RoomInfo r = p.Rooms[i]; minH = Math.Min(minH, r.Height); maxH = Math.Max(maxH, r.Height); minW = Math.Min(minW, r.Width); maxW = Math.Max(maxW, r.Width); }
            int maxVent = 0; int longVent = 0; foreach (VentInfo v in p.Vents) { maxVent = Math.Max(maxVent, v.Length); if (v.Length > MaxCorridorLength) longVent++; }
            int dist = ShortestRoomPathEdges(p);
            int walkShare = horiz == 0 ? 0 : w * 100 / horiz, lowShare = horiz == 0 ? 0 : (c + cr) * 100 / horiz;
            var tierCounts = new int[Tiers.Length];
            foreach (RoomInfo r in p.Rooms) for (int ti = 0; ti < Tiers.Length; ti++) if (r.Tier == Tiers[ti].Name) { tierCounts[ti]++; break; }
            string tierSummary = " tiers=" + string.Join("/", tierCounts);
            return "seed=" + p.Seed + " rooms=" + p.Rooms.Count + " grid=" + gc + " links=" + p.Links.Count + " walk=" + w + " crouch=" + c + " crawl=" + cr + " barbed=" + barb + " rope=" + rope + " vents=" + p.Vents.Count + " routeRooms=" + (dist + 1) + " routeMid=" + (dist - 1) + " walkShare=" + walkShare + "% lowShare=" + lowShare + "% maxVentLen=" + maxVent + " longVent=" + longVent + " maxWalkLen=" + maxWalkLen + " longCorridor=" + longCorr + " innerH=" + minH + ".." + maxH + " innerW=" + minW + ".." + maxW + " loot=" + p.Loot.Count + " fences=" + p.Fences.Count + " hallCol=" + p.HallCol + tierSummary + " ropeMaxDeg=" + GetMaxRopeDegree(p) + " bpRooms=" + p.BlueprintUses.Count + " bpBuildings=" + p.BlueprintBuildings.Count + " bpItems=" + p.BlueprintItems.Count + " blueSpawns=" + p.BlueSpawnXs.Count + " redSpawns=" + p.RedSpawnXs.Count;
        }

        public static int GetMaxRopeDegree(ArenaPlan p) { var d = new int[p.Rooms.Count]; foreach (LinkInfo l in p.Links) if (l.Kind == EdgeKind.Rope) { d[l.A]++; d[l.B]++; } int m = 0; foreach (int v in d) if (v > m) m = v; return m; }
    }
}
