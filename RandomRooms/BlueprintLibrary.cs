using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
#pragma warning disable 0649 // Newtonsoft.Json populates these DTO fields by reflection.

namespace CU_RandomRooms
{
    /// <summary>DTO shared by both the source building_map save and generated placements.</summary>
    public sealed class BlueprintBuilding
    {
        public string id; public float x, y, rot, health;
        public int? blockX, blockY;
        public bool? hasClimbable, climbAutoSet, climbLocalPoints;
        public float[] climbPointX, climbPointY;
        public float? climbTotalLength, climbScaleX, climbScaleY, climbChildScaleX, climbChildScaleY;
    }

    public sealed class BlueprintLiquid { public string liquidId; public float amount; }

    public sealed class BlueprintItem
    {
        public string id; public float x, y, rot;
        public float? condition; public bool? favourited;
        public float? ammoRounds, gunRoundsInMag, gunMagCapacity, batteryMaxCharge;
        public bool? gunHasMag, gunSafe, gunRacked;
        public List<BlueprintLiquid> liquidStacks;
        public bool? isSuper, superLockDurability, superNoGravity;
        public int? parentIndex; public bool? containerItemsVisible;
    }

    internal sealed class BlueprintSaveFile
    {
        public int version, width, height;
        public string saveName, saveDate;
        public ushort[] blocks;
        public string fluidsBase64;
        public List<BlueprintBuilding> buildings;
        public List<BlueprintItem> items;
    }

    internal sealed class BlueprintManifestRoom
    {
        public int id, row, col, x0, y0, x1, y1, floor, innerX0, innerY1, outerW, outerH;
        public string name, tier, label;
        public float centerWorldX, centerWorldY;
        public bool authorRoom;
    }

    internal sealed class BlueprintManifestFile
    {
        public string schema, saveName;
        public int width, height;
        public List<BlueprintManifestRoom> rooms;
    }

    /// <summary>One authored room, with block cells and entity coordinates normalized to its inner box bottom-left.</summary>
    public sealed class BlueprintTemplate
    {
        public string SourceName, Tier, Label;
        public int SourceId, SourceRow, SourceCol, Width, Height;
        public ushort[] Cells;
        /// <summary>Optional authored fluid grid (same Width*Height layout as Cells; x*Height+y).</summary>
        public byte[] Fluids;
        public int FluidCells;
        public List<BlueprintBuilding> Buildings = new List<BlueprintBuilding>();
        public List<BlueprintItem> Items = new List<BlueprintItem>();
        public int NonAirBlocks;
        public int ClimbableCount;
        public override string ToString() { return SourceName + "(" + Tier + "," + NonAirBlocks + "b/" + Buildings.Count + "bld/" + Items.Count + "it)"; }
    }

    /// <summary>
    /// Reads an authored building map (e.g. building_map1.json) plus the generated manifest.
    /// Only author rooms with actual content become templates. Exact duplicate entity rows are dropped.
    /// All template coordinates are relative to the room's interior origin (innerX0, floor), in tile units.
    /// </summary>
    public sealed class BlueprintLibrary
    {
        public string SourcePath, SaveName, SavedAt;
        public readonly List<BlueprintTemplate> Templates = new List<BlueprintTemplate>();
        public readonly List<string> Warnings = new List<string>();
        public int RawBuildings, RawItems, UniqueBuildings, UniqueItems, UnassignedBuildings, UnassignedItems, DuplicateBuildingsDropped;
        public int RawBlockChanges;

        public IEnumerable<BlueprintTemplate> ForTier(string tier)
        {
            foreach (BlueprintTemplate t in Templates) if (string.Equals(t.Tier, tier, StringComparison.OrdinalIgnoreCase)) yield return t;
        }

        public int CountForTier(string tier) { int n = 0; foreach (BlueprintTemplate t in ForTier(tier)) n++; return n; }

        public string Summary()
        {
            return "save=" + SaveName + " templates=" + Templates.Count + " rawBlocksChanged=" + RawBlockChanges + " rawBuildings=" + RawBuildings + " unique=" + UniqueBuildings + " dupDropped=" + DuplicateBuildingsDropped + " rawItems=" + RawItems + " unassignedBuildings=" + UnassignedBuildings + " unassignedItems=" + UnassignedItems;
        }

        public static BlueprintLibrary Load(string savePath, string manifestPath)
        {
            BlueprintLibrary lib = new BlueprintLibrary();
            lib.SourcePath = savePath;
            BlueprintSaveFile sf = JsonConvert.DeserializeObject<BlueprintSaveFile>(File.ReadAllText(savePath));
            BlueprintManifestFile mf = JsonConvert.DeserializeObject<BlueprintManifestFile>(File.ReadAllText(manifestPath));
            if (sf == null || mf == null) throw new InvalidDataException("blueprint save/manifest unreadable");
            if (sf.width != 1024 || sf.height != 1024 || sf.blocks == null || sf.blocks.Length != 1024 * 1024)
                throw new InvalidDataException("blueprint save must be a 1024x1024 world with 1048576 blocks");
            if (mf.rooms == null || mf.rooms.Count == 0) throw new InvalidDataException("manifest has no rooms");
            lib.SaveName = sf.saveName ?? Path.GetFileNameWithoutExtension(savePath);
            lib.SavedAt = sf.saveDate ?? "";
            List<BlueprintManifestRoom> rooms = mf.rooms;
            Dictionary<BlueprintManifestRoom, BlueprintTemplate> map = new Dictionary<BlueprintManifestRoom, BlueprintTemplate>();
            foreach (BlueprintManifestRoom rr in rooms)
            {
                int ix1 = rr.x1 - 2;
                BlueprintTemplate t = new BlueprintTemplate { SourceName = rr.name, SourceId = rr.id, SourceRow = rr.row, SourceCol = rr.col, Tier = rr.tier, Label = rr.label, Width = ix1 - rr.innerX0, Height = rr.innerY1 - rr.floor };
                t.Cells = new ushort[Math.Max(0, t.Width) * Math.Max(0, t.Height)];
                map[rr] = t;
            }

            byte[] fluidFlat = null;
            if (!string.IsNullOrEmpty(sf.fluidsBase64))
            {
                try { fluidFlat = Convert.FromBase64String(sf.fluidsBase64); }
                catch (FormatException) { lib.Warnings.Add("fluidsBase64 invalid - fluids ignored"); }
            }

            // Deduplicate exact duplicate rows (the source world can contain multiple copies of one entity).
            HashSet<string> seenB = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> seenI = new HashSet<string>(StringComparer.Ordinal);
            List<BlueprintBuilding> rawB = sf.buildings ?? new List<BlueprintBuilding>();
            List<BlueprintItem> rawI = sf.items ?? new List<BlueprintItem>();
            lib.RawBuildings = rawB.Count; lib.RawItems = rawI.Count;

            foreach (BlueprintManifestRoom rr in rooms)
            {
                BlueprintTemplate t = map[rr];
                int ix1 = rr.x1 - 2;
                for (int rx = 0; rx < t.Width; rx++) for (int ry = 0; ry < t.Height; ry++)
                {
                    ushort b = sf.blocks[(rr.innerX0 + rx) * 1024 + rr.floor + ry];
                    if (b != 0) { t.Cells[rx * t.Height + ry] = b; t.NonAirBlocks++; lib.RawBlockChanges++; }
                    if (fluidFlat != null && fluidFlat.Length == 1024 * 1024)
                    {
                        byte fv = fluidFlat[(rr.innerX0 + rx) * 1024 + rr.floor + ry];
                        if (fv != 0)
                        {
                            if (t.Fluids == null) t.Fluids = new byte[t.Width * t.Height];
                            t.Fluids[rx * t.Height + ry] = fv; t.FluidCells++;
                        }
                    }
                }
            }

            foreach (BlueprintBuilding src in rawB)
            {
                string key = JsonConvert.SerializeObject(src);
                if (!seenB.Add(key)) { lib.DuplicateBuildingsDropped++; continue; }
                BlueprintManifestRoom owner = FindBuildingOwner(src, rooms, map);
                if (owner == null) { lib.UnassignedBuildings++; continue; }
                BlueprintTemplate t = map[owner];
                BlueprintBuilding b = NormalizeBuilding(src, owner);
                t.Buildings.Add(b);
                if (b.hasClimbable == true) t.ClimbableCount++;
            }

            foreach (BlueprintItem src in rawI)
            {
                string key = JsonConvert.SerializeObject(src);
                if (!seenI.Add(key)) continue;
                int tx = (int)Math.Floor(src.x + 512f), ty = (int)Math.Floor(src.y + 512f);
                BlueprintManifestRoom owner = rooms.FirstOrDefault(r => tx >= r.innerX0 && tx < r.x1 - 2 && ty >= r.floor && ty < r.innerY1);
                if (owner == null) { lib.UnassignedItems++; continue; }
                map[owner].Items.Add(NormalizeItem(src, owner));
            }
            lib.UniqueBuildings = lib.RawBuildings - lib.DuplicateBuildingsDropped - lib.UnassignedBuildings;
            lib.UniqueItems = lib.RawItems - lib.UnassignedItems;

            foreach (BlueprintManifestRoom rr in rooms)
            {
                BlueprintTemplate t = map[rr];
                if (t.NonAirBlocks > 0 || t.Buildings.Count > 0 || t.Items.Count > 0 || t.FluidCells > 0) lib.Templates.Add(t);
            }
            return lib;
        }

        static BlueprintManifestRoom FindBuildingOwner(BlueprintBuilding b, List<BlueprintManifestRoom> rooms, Dictionary<BlueprintManifestRoom, BlueprintTemplate> map)
        {
            if (b.blockX.HasValue && b.blockY.HasValue)
            {
                BlueprintManifestRoom byAnchor = rooms.FirstOrDefault(r => b.blockX.Value >= r.x0 && b.blockX.Value < r.x1 && b.blockY.Value >= r.y0 && b.blockY.Value < r.y1);
                if (byAnchor != null) return byAnchor;
            }
            int tx = (int)Math.Floor(b.x + 512f), ty = (int)Math.Floor(b.y + 512f);
            return rooms.FirstOrDefault(r => tx >= r.innerX0 && tx < r.x1 - 2 && ty >= r.floor && ty < r.innerY1);
        }

        static float CX(BlueprintManifestRoom r, float worldX) { return worldX + 512f - r.innerX0; }
        static float CY(BlueprintManifestRoom r, float worldY) { return worldY + 512f - r.floor; }

        static BlueprintBuilding NormalizeBuilding(BlueprintBuilding s, BlueprintManifestRoom r)
        {
            BlueprintBuilding b = new BlueprintBuilding { id = s.id, x = CX(r, s.x), y = CY(r, s.y), rot = s.rot, health = s.health, blockX = s.blockX.HasValue ? s.blockX - r.innerX0 : null, blockY = s.blockY.HasValue ? s.blockY - r.floor : null, hasClimbable = s.hasClimbable, climbAutoSet = s.climbAutoSet, climbLocalPoints = s.climbLocalPoints, climbTotalLength = s.climbTotalLength, climbScaleX = s.climbScaleX, climbScaleY = s.climbScaleY, climbChildScaleX = s.climbChildScaleX, climbChildScaleY = s.climbChildScaleY };
            if (s.climbPointX != null && s.climbPointY != null && s.climbPointX.Length == s.climbPointY.Length)
            {
                b.climbPointX = new float[s.climbPointX.Length]; b.climbPointY = new float[s.climbPointY.Length];
                for (int i = 0; i < s.climbPointX.Length; i++) { b.climbPointX[i] = CX(r, s.climbPointX[i]); b.climbPointY[i] = CY(r, s.climbPointY[i]); }
            }
            return b;
        }

        static BlueprintItem NormalizeItem(BlueprintItem s, BlueprintManifestRoom r)
        {
            return new BlueprintItem { id = s.id, x = CX(r, s.x), y = CY(r, s.y), rot = s.rot, condition = s.condition, favourited = s.favourited, ammoRounds = s.ammoRounds, gunRoundsInMag = s.gunRoundsInMag, gunMagCapacity = s.gunMagCapacity, batteryMaxCharge = s.batteryMaxCharge, gunHasMag = s.gunHasMag, gunSafe = s.gunSafe, gunRacked = s.gunRacked, liquidStacks = s.liquidStacks, isSuper = s.isSuper, superLockDurability = s.superLockDurability, superNoGravity = s.superNoGravity, parentIndex = s.parentIndex, containerItemsVisible = s.containerItemsVisible };
        }

        public static BlueprintBuilding ShiftBuilding(BlueprintBuilding t, int destIX0, int destFloor)
        {
            BlueprintBuilding b = new BlueprintBuilding { id = t.id, x = t.x + destIX0 - 512f, y = t.y + destFloor - 512f, rot = t.rot, health = t.health, blockX = t.blockX.HasValue ? t.blockX + destIX0 : null, blockY = t.blockY.HasValue ? t.blockY + destFloor : null, hasClimbable = t.hasClimbable, climbAutoSet = t.climbAutoSet, climbLocalPoints = t.climbLocalPoints, climbTotalLength = t.climbTotalLength, climbScaleX = t.climbScaleX, climbScaleY = t.climbScaleY, climbChildScaleX = t.climbChildScaleX, climbChildScaleY = t.climbChildScaleY };
            if (t.climbPointX != null && t.climbPointY != null && t.climbPointX.Length == t.climbPointY.Length)
            {
                b.climbPointX = new float[t.climbPointX.Length]; b.climbPointY = new float[t.climbPointY.Length];
                for (int i = 0; i < t.climbPointX.Length; i++) { b.climbPointX[i] = t.climbPointX[i] + destIX0 - 512f; b.climbPointY[i] = t.climbPointY[i] + destFloor - 512f; }
            }
            return b;
        }

        public static BlueprintItem ShiftItem(BlueprintItem t, int destIX0, int destFloor)
        {
            return new BlueprintItem { id = t.id, x = t.x + destIX0 - 512f, y = t.y + destFloor - 512f, rot = t.rot, condition = t.condition, favourited = t.favourited, ammoRounds = t.ammoRounds, gunRoundsInMag = t.gunRoundsInMag, gunMagCapacity = t.gunMagCapacity, batteryMaxCharge = t.batteryMaxCharge, gunHasMag = t.gunHasMag, gunSafe = t.gunSafe, gunRacked = t.gunRacked, liquidStacks = t.liquidStacks, isSuper = t.isSuper, superLockDurability = t.superLockDurability, superNoGravity = t.superNoGravity, parentIndex = t.parentIndex, containerItemsVisible = t.containerItemsVisible };
        }
    }
}
