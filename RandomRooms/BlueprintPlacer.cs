using System;
using System.Collections.Generic;

namespace CU_RandomRooms
{
    public sealed class BlueprintPlacement
    {
        public int RoomId; public string RoomName = "", Tier = "", Template = "";
        public int BlocksApplied, BlocksSkippedProtected, Buildings, Items, BuildingsSkipped, ItemsSkipped, FluidCells, ClimbablesTrimmed;
        public float KeptPercent;
    }

    /// <summary>
    /// Stamps authored building_map1 rooms onto same-tier random rooms as blueprints.
    /// Doorways, rope wells and vent mouths always win over template blocks/entities.
    /// A template is kept only if the complete arena still passes the graph reachability checks.
    /// </summary>
    public static class BlueprintPlacer
    {
        internal static int Apply(ArenaPlan p, BlueprintLibrary lib, Rng rng)
        {
            int accepted = 0;
            if (lib == null || lib.Templates.Count == 0) return 0;
            p.HasLoungeBlueprint = lib.CountForTier("Lounge") > 0;
            var grid = new List<RoomInfo>();
            for (int i = 0; i < p.Rooms.Count - 3; i++) if (lib.CountForTier(p.Rooms[i].Tier) > 0) grid.Add(p.Rooms[i]);
            rng.Shuffle(grid);
            foreach (RoomInfo rm in grid)
            {
                var ts = new List<BlueprintTemplate>(lib.ForTier(rm.Tier));
                rng.Shuffle(ts);
                // v0.27: do not stop at the first stamp that barely passes. Try every shuffled
                // same-size candidate from the untouched room, roll it back, and keep the one
                // that retains the largest share of its authored blocks + buildings + items.
                // The previous first-success loop was the main reason small rooms looked empty.
                int W = rm.Width, H = rm.Height, S = ArenaPlan.Size;
                ushort[] baseB = new ushort[W * H]; byte[] baseF = new byte[W * H];
                for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
                {
                    int bi = (rm.IX0 + rx) * S + rm.Floor + ry;
                    baseB[rx * H + ry] = p.Blocks[bi]; baseF[rx * H + ry] = p.Fluids[bi];
                }
                int baseBld = p.BlueprintBuildings.Count, baseIt = p.BlueprintItems.Count, baseUse = p.BlueprintUses.Count;
                BlueprintTemplate best = null; float bestKeep = -1f;
                foreach (BlueprintTemplate t in ts)
                {
                    float keep;
                    if (TryApplyTemplate(p, rm, t, out keep))
                    {
                        if (keep > bestKeep + 0.0001f) { bestKeep = keep; best = t; }
                        Restore(p, rm, baseB, baseF, baseBld, baseIt, baseUse);
                    }
                }
                if (best != null)
                {
                    float keep;
                    if (TryApplyTemplate(p, rm, best, out keep)) accepted++;
                }
            }
            // v0.27 spawn pairing fix: Blue and Red used to receive spawn[0] (always BlueSpawn).
            // Pair each side by its authoring-room source name, falling back to tier order only if missing.
            if (p.Blue != null && p.Red != null)
            {
                var spawn = new List<BlueprintTemplate>(lib.ForTier("Spawn"));
                if (spawn.Count > 0)
                {
                    BlueprintTemplate blueT = spawn.Find(t => string.Equals(t.SourceName, "BlueSpawn", StringComparison.OrdinalIgnoreCase)) ?? spawn[0];
                    BlueprintTemplate redT = spawn.Find(t => string.Equals(t.SourceName, "RedSpawn", StringComparison.OrdinalIgnoreCase)) ?? spawn[spawn.Count - 1];
                    float keep;
                    if (TryApplyTemplate(p, p.Blue, blueT, out keep)) accepted++;
                    if (TryApplyTemplate(p, p.Red, redT, out keep)) accepted++;
                }
            }
            // v0.27.4: the authored lounge (AuthorLounge in building_map1) was never stamped in
            // random arenas because Apply skipped p.Hall like the old empty lounge. It is a real
            // blueprint now (34 buildings + 4 items, zero manual blocks) and is stamped as-is;
            // the hall has no doors/links/ropes/vents, so it stays an isolated spectator room.
            if (p.Hall != null)
            {
                var lounges = new List<BlueprintTemplate>(lib.ForTier("Lounge"));
                if (lounges.Count > 0)
                {
                    BlueprintTemplate loungeT = lounges.Find(t => string.Equals(t.SourceName, "AuthorLounge", StringComparison.OrdinalIgnoreCase)) ?? lounges[0];
                    float loungeKeep;
                    if (TryApplyTemplate(p, p.Hall, loungeT, out loungeKeep)) accepted++;
                }
            }
            p.BlueSpawnXs = FindSpawnXs(p, p.Blue);
            p.RedSpawnXs = FindSpawnXs(p, p.Red);
            return accepted;
        }

        static bool TryApplyTemplate(ArenaPlan p, RoomInfo rm, BlueprintTemplate t, out float keptPercent)
        {
            keptPercent = 0f;
            if (rm.Width != t.Width || rm.Height != t.Height) return false;
            int W = rm.Width, H = rm.Height, S = ArenaPlan.Size;
            bool[] prot = new bool[W * H];
            BuildProtected(p, rm, prot);
            ushort[] backup = new ushort[W * H];
            byte[] backupF = new byte[W * H];
            for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
            {
                int bi = (rm.IX0 + rx) * S + rm.Floor + ry;
                backup[rx * H + ry] = p.Blocks[bi]; backupF[rx * H + ry] = p.Fluids[bi];
            }
            int oldB = p.BlueprintBuildings.Count, oldI = p.BlueprintItems.Count, oldU = p.BlueprintUses.Count;
            try
            {
                BlueprintPlacement use = new BlueprintPlacement { RoomId = rm.Id, RoomName = rm.Name, Tier = rm.Tier, Template = t.SourceName };
                for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
                {
                    ushort b = t.Cells[rx * H + ry]; if (b == 0) continue;
                    if (prot[rx * H + ry]) { use.BlocksSkippedProtected++; continue; }
                    p.Blocks[(rm.IX0 + rx) * S + rm.Floor + ry] = b; use.BlocksApplied++;
                }
                if (t.Fluids != null && t.Fluids.Length == W * H)
                    for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
                    {
                        byte fv = t.Fluids[rx * H + ry]; if (fv == 0 || prot[rx * H + ry]) continue;
                        p.Fluids[(rm.IX0 + rx) * S + rm.Floor + ry] = fv; use.FluidCells++;
                    }
                foreach (BlueprintBuilding sb in t.Buildings)
                {
                    if (HitsProtected(sb, prot, W, H)) { use.BuildingsSkipped++; continue; }
                    BlueprintBuilding shifted = BlueprintLibrary.ShiftBuilding(sb, rm.IX0, rm.Floor);
                    // v0.27: drop only genuinely corrupt saved anchors (L3 has LifePodLight (-552,-506),
                    // BlueSpawn has terminal (-30,-429)). Valid anchors may sit one tile outside the
                    // interior (floor tile below, ceiling light anchor, wall flower), so allow ±4.
                    if (shifted.blockX.HasValue != shifted.blockY.HasValue) { shifted.blockX = null; shifted.blockY = null; }
                    else if (shifted.blockX.HasValue)
                    {
                        int ax = shifted.blockX.Value, ay = shifted.blockY.Value;
                        if (ax < rm.IX0 - 4 || ax > rm.IX0 + W + 4 || ay < rm.Floor - 4 || ay > rm.Floor + H + 4) { shifted.blockX = null; shifted.blockY = null; }
                    }
                    if (TrimClimbableToRoom(shifted, rm)) use.ClimbablesTrimmed++;
                    p.BlueprintBuildings.Add(shifted);
                    use.Buildings++;
                }
                foreach (BlueprintItem si in t.Items)
                {
                    if (ItemHitsProtected(si, prot, W, H)) { use.ItemsSkipped++; continue; }
                    p.BlueprintItems.Add(BlueprintLibrary.ShiftItem(si, rm.IX0, rm.Floor));
                    use.Items++;
                }
                if (use.BlocksApplied == 0 && use.Buildings == 0 && use.Items == 0 && use.FluidCells == 0) { Restore(p, rm, backup, backupF, oldB, oldI, oldU); return false; }
                int contentTotal = t.NonAirBlocks + t.Buildings.Count + t.Items.Count + t.FluidCells;
                int contentKept = use.BlocksApplied + use.Buildings + use.Items + use.FluidCells;
                use.KeptPercent = contentTotal <= 0 ? 100f : 100f * contentKept / contentTotal;
                p.BlueprintUses.Add(use);
                string why;
                if (!ArenaGenerator.VerifyReachability(p, out why)) { Restore(p, rm, backup, backupF, oldB, oldI, oldU); return false; }
                keptPercent = use.KeptPercent;
                return true;
            }
            catch
            {
                Restore(p, rm, backup, backupF, oldB, oldI, oldU);
                return false;
            }
        }

        static void Restore(ArenaPlan p, RoomInfo rm, ushort[] backup, byte[] backupF, int oldB, int oldI, int oldU)
        {
            int W = rm.Width, H = rm.Height, S = ArenaPlan.Size;
            for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
            {
                int bi = (rm.IX0 + rx) * S + rm.Floor + ry;
                p.Blocks[bi] = backup[rx * H + ry]; p.Fluids[bi] = backupF[rx * H + ry];
            }
            if (p.BlueprintBuildings.Count > oldB) p.BlueprintBuildings.RemoveRange(oldB, p.BlueprintBuildings.Count - oldB);
            if (p.BlueprintItems.Count > oldI) p.BlueprintItems.RemoveRange(oldI, p.BlueprintItems.Count - oldI);
            if (p.BlueprintUses.Count > oldU) p.BlueprintUses.RemoveRange(oldU, p.BlueprintUses.Count - oldU);
        }

        static void Mark(bool[] prot, int W, int H, int x, int y) { if (x >= 0 && x < W && y >= 0 && y < H) prot[x * H + y] = true; }

        static void BuildProtected(ArenaPlan p, RoomInfo rm, bool[] prot)
        {
            int W = rm.Width, H = rm.Height;
            // v0.27: protect ONLY the innermost column of each doorway mouth, not a 3-column
            // cut through the authored landing artwork. Any deeper clearance is verified by BFS.
            foreach (LinkInfo li in p.Links)
            {
                if (li.Kind == EdgeKind.Rope) continue;
                if (li.XMin == rm.IX1) for (int ry = li.Y - rm.Floor; ry < li.Y - rm.Floor + li.Height; ry++) Mark(prot, W, H, W - 1, ry);
                if (li.XMax + 1 == rm.IX0) for (int ry = li.Y - rm.Floor; ry < li.Y - rm.Floor + li.Height; ry++) Mark(prot, W, H, 0, ry);
            }
            foreach (RopeInfo r in p.Ropes)
            {
                int x0 = r.XMin - rm.IX0, x1 = x0 + r.Width;
                if (rm.Id == r.LowerRoom) for (int rx = x0; rx < x1; rx++) for (int ry = 0; ry < H; ry++) Mark(prot, W, H, rx, ry);
                if (rm.Id == r.UpperRoom) for (int rx = x0; rx < x1; rx++) for (int ry = 0; ry < Math.Min(H, ArenaGenerator.RopeDoorHeight); ry++) Mark(prot, W, H, rx, ry);
            }
            foreach (VentInfo v in p.Vents)
            {
                if (v.TargetRoom != rm.Id) continue;
                int x0 = v.XMin - rm.IX0, x1 = x0 + v.Width;
                for (int rx = x0; rx < x1; rx++) for (int ry = 0; ry < Math.Min(H, 8); ry++) Mark(prot, W, H, rx, ry);
            }
        }

        static bool HitsProtected(BlueprintBuilding b, bool[] prot, int W, int H)
        {
            // v0.27: test only the building's real anchor position. The saved blockX/blockY
            // values in authored templates are stale from the building-map editor (S1 crates
            // still pointed at y=-1 etc.) and incorrectly discarded whole stacks of crates.
            int x = (int)Math.Floor(b.x), y = (int)Math.Floor(b.y);
            return x >= 0 && x < W && y >= 0 && y < H && prot[x * H + y];
        }

        static bool ItemHitsProtected(BlueprintItem it, bool[] prot, int W, int H)
        {
            int x = (int)Math.Floor(it.x), y = (int)Math.Floor(it.y);
            return x >= 0 && x < W && y >= 0 && y < H && prot[x * H + y];
        }

        // v0.27: authored M2/M3/M5/S5/S6/L1 templates contain climbing ropes whose saved top
        // points are above the room ceiling (e.g. M2 top Y=38 in a 32-high room, S5 34 in a 20-high
        // room). Restored verbatim, only the visible part could be climbed. Keep the authored
        // bottom/anchor and trim the top into the room interior (top <= H-1), updating the rope
        // length and visual Y scale so the visible rope and the usable points agree.
        static bool TrimClimbableToRoom(BlueprintBuilding b, RoomInfo rm)
        {
            if (b.hasClimbable != true || b.climbLocalPoints == true || b.climbAutoSet == true) return false;
            if (b.climbPointX == null || b.climbPointY == null || b.climbPointX.Length != b.climbPointY.Length || b.climbPointX.Length < 2) return false;
            float floorWorld = rm.Floor - 512f;
            float maxWorld = floorWorld + rm.Height - 1f;
            float maxY = float.MinValue;
            for (int i = 0; i < b.climbPointY.Length; i++) if (b.climbPointY[i] > maxY) maxY = b.climbPointY[i];
            if (maxY <= maxWorld) return false;
            double oldLen = 0;
            for (int i = 1; i < b.climbPointX.Length; i++) { float dx = b.climbPointX[i] - b.climbPointX[i - 1], dy = b.climbPointY[i] - b.climbPointY[i - 1]; oldLen += Math.Sqrt(dx * dx + dy * dy); }
            int changed = 0;
            for (int i = 0; i < b.climbPointY.Length; i++) if (b.climbPointY[i] > maxWorld) { b.climbPointY[i] = maxWorld; changed++; }
            if (changed == 0) return false;
            double newLen = 0;
            for (int i = 1; i < b.climbPointX.Length; i++) { float dx = b.climbPointX[i] - b.climbPointX[i - 1], dy = b.climbPointY[i] - b.climbPointY[i - 1]; newLen += Math.Sqrt(dx * dx + dy * dy); }
            if (newLen <= 0.001 || oldLen <= 0.001) return false;
            float ratio = (float)(newLen / oldLen);
            b.climbScaleY = (b.climbScaleY ?? 1f) * ratio;
            b.climbTotalLength = (float)newLen;
            return true;
        }

        /// <summary>Find spaced, mostly clear floor positions for spawns in the (possibly dressed) spawn room.</summary>
        public static List<int> FindSpawnXs(ArenaPlan p, RoomInfo rm)
        {
            var result = new List<int>();
            if (rm == null) return result;
            int S = ArenaPlan.Size, last = -1000;
            for (int x = rm.IX0 + 1; x < rm.IX1 - 1; x++)
            {
                if (x - last < 3) continue;
                bool clear = true;
                for (int dx = -1; dx <= 1 && clear; dx++)
                    for (int y = rm.Floor; y < Math.Min(rm.IY1, rm.Floor + 6); y++)
                        if (p.Blocks[(x + dx) * S + y] != ArenaGenerator.Air) { clear = false; break; }
                if (!clear) continue;
                float wx0 = rm.IX0 - 512f, wx1 = rm.IX1 - 512f, wy0 = rm.Floor - 512f, wy1 = rm.Floor - 512f + 6f;
                foreach (BlueprintBuilding b in p.BlueprintBuildings)
                {
                    // IMPORTANT: building.x is a WORLD coordinate; the old comparison mixed tile and world units.
                    if (b.x < wx0 - 1f || b.x >= wx1 + 1f || b.y < wy0 - 1f || b.y >= wy1) continue;
                    if (Math.Abs(b.x - (x + 0.5f - 512f)) < 3.0f) { clear = false; break; }
                }
                if (!clear) continue;
                result.Add(x); last = x;
            }
            return result;
        }
    }
}
