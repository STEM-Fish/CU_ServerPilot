using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
#pragma warning disable 0649
namespace CU_RandomRooms
{
    /// <summary>One independently saved authored room. Coordinates are relative to its interior (innerX0, floor).</summary>
    public sealed class RoomBlueprintFile
    {
        public string schema; public string name, tier, label;
        public int width, height, outerW, outerH;
        public string savedAt; public string sourceMap;
        public ushort[] blocks;                 // x*height+y full relative interior (including zeros)
        public string fluidsBase64;             // same ordering, optional
        public List<BlueprintBuilding> buildings;
        public List<BlueprintItem> items;
    }

    public static class RoomBlueprintStore
    {
        public const string Schema = "cu_room_blueprint/v1";
        public const string FolderName = "room_blueprints";

        public static List<RoomBlueprintFile> LoadFiles(string dir, List<string> warnings = null)
        {
            var list = new List<RoomBlueprintFile>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            foreach (string path in Directory.GetFiles(dir, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    RoomBlueprintFile f = JsonConvert.DeserializeObject<RoomBlueprintFile>(File.ReadAllText(path));
                    if (f == null || string.IsNullOrEmpty(f.name)) { warnings?.Add("room file has no name: " + Path.GetFileName(path)); continue; }
                    if (f.width <= 0 || f.height <= 0 || f.blocks == null || f.blocks.Length != f.width * f.height) { warnings?.Add("room file invalid size: " + Path.GetFileName(path)); continue; }
                    list.Add(f);
                }
                catch (Exception e) { warnings?.Add("room file failed: " + Path.GetFileName(path) + ": " + e.Message); }
            }
            return list;
        }

        public static BlueprintTemplate ToTemplate(RoomBlueprintFile f)
        {
            int H = f.height;
            BlueprintTemplate t = new BlueprintTemplate
            {
                SourceName = f.name, Tier = f.tier, Label = f.label, Width = f.width, Height = H,
                Cells = (ushort[])f.blocks.Clone(),
                Buildings = f.buildings ?? new List<BlueprintBuilding>(),
                Items = f.items ?? new List<BlueprintItem>()
            };
            for (int i = 0; i < t.Cells.Length; i++) if (t.Cells[i] != 0) { t.NonAirBlocks++; }
            foreach (BlueprintBuilding b in t.Buildings) if (b.hasClimbable == true) t.ClimbableCount++;
            if (!string.IsNullOrEmpty(f.fluidsBase64))
            {
                try
                {
                    byte[] raw = Convert.FromBase64String(f.fluidsBase64);
                    if (raw.Length == f.width * f.height)
                    {
                        int n = 0; for (int i = 0; i < raw.Length; i++) if (raw[i] != 0) n++;
                        if (n > 0) { t.Fluids = raw; t.FluidCells = n; }
                    }
                } catch (FormatException) { }
            }
            return t;
        }

        /// <summary>Build a blueprint library from independently saved rooms (one file per room).</summary>
        public static BlueprintLibrary LoadLibrary(string dir, List<string> warnings = null)
        {
            BlueprintLibrary lib = new BlueprintLibrary { SourcePath = dir, SaveName = "room_blueprints", SavedAt = "" };
            var ww = warnings ?? lib.Warnings;
            List<RoomBlueprintFile> files = LoadFiles(dir, ww);
            foreach (RoomBlueprintFile f in files)
            {
                BlueprintTemplate t = ToTemplate(f);
                if (t.NonAirBlocks > 0 || t.Buildings.Count > 0 || t.Items.Count > 0 || t.FluidCells > 0) lib.Templates.Add(t);
                lib.RawBuildings += t.Buildings.Count; lib.UniqueBuildings += t.Buildings.Count;
                lib.RawItems += t.Items.Count; lib.UniqueItems += t.Items.Count; lib.RawBlockChanges += t.NonAirBlocks;
            }
            return lib;
        }

        /// <summary>Auto-load each saved room file into the same-named slot of a fresh blank building map.</summary>
        public static int ApplyNamedToBuildingMap(ArenaPlan p, string dir, out string report)
        {
            var notes = new List<string>(); int applied = 0;
            List<RoomBlueprintFile> files = LoadFiles(dir, notes);
            foreach (RoomBlueprintFile f in files)
            {
                RoomInfo rm = p.Rooms.FirstOrDefault(r => string.Equals(r.Name, f.name, StringComparison.OrdinalIgnoreCase));
                if (rm == null) { notes.Add(f.name + "=no-slot(new layout?)"); continue; }
                if (rm.Width != f.width || rm.Height != f.height) { notes.Add(f.name + "=size-mismatch"); continue; }
                BlueprintTemplate t = ToTemplate(f);
                int W = rm.Width, H = rm.Height, S = ArenaPlan.Size;
                for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
                {
                    int bi = (rm.IX0 + rx) * S + rm.Floor + ry;
                    p.Blocks[bi] = t.Cells[rx * H + ry];
                    p.Fluids[bi] = (t.Fluids != null) ? t.Fluids[rx * H + ry] : (byte)0;
                }
                if (t.Buildings != null) foreach (BlueprintBuilding b in t.Buildings) p.BlueprintBuildings.Add(BlueprintLibrary.ShiftBuilding(b, rm.IX0, rm.Floor));
                if (t.Items != null) foreach (BlueprintItem it in t.Items) p.BlueprintItems.Add(BlueprintLibrary.ShiftItem(it, rm.IX0, rm.Floor));
                applied++; notes.Add(f.name + "=" + t.NonAirBlocks + "b/" + t.Buildings.Count + "bld/" + t.Items.Count + "it" + (t.FluidCells > 0 ? "/fluid" + t.FluidCells : ""));
            }
            report = "room files=" + files.Count + " applied=" + applied + (notes.Count > 0 ? " [" + string.Join(",", notes) + "]" : "");
            return applied;
        }
    }
}
