using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using Newtonsoft.Json;
using UnityEngine;

namespace CU_RandomRooms
{
    /// <summary>Unity-side bridge: capture the authored room which is currently loaded and write its standalone file.</summary>
    public static class RoomBlueprintRuntime
    {
        public static string RoomDirectory => Path.Combine(Paths.PluginPath, "CU_ServerPilot", RoomBlueprintStore.FolderName);

        public static RoomInfo FindRoom(ArenaPlan p, string name)
        {
            if (p == null || string.IsNullOrEmpty(name)) return null;
            return p.Rooms.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Capture blocks+fluids+buildings+items of one room from the CURRENT live world.</summary>
        public static RoomBlueprintFile CaptureRoom(ArenaPlan p, string roomName)
        {
            if (p == null) return null;
            RoomInfo rm = FindRoom(p, roomName);
            if (rm == null) return null;
            CU_ServerPilot.MapSave.SaveData snap = CU_ServerPilot.MapSave.CaptureAllNow();
            if (snap == null || snap.width != 1024 || snap.height != 1024 || snap.blocks == null) return null;
            int W = rm.Width, H = rm.Height;
            var f = new RoomBlueprintFile
            {
                schema = RoomBlueprintStore.Schema, name = rm.Name, tier = rm.Tier, label = BuildingMapGenerator.SizeLabel(rm.Tier),
                width = W, height = H, outerW = rm.X1 - rm.X0, outerH = rm.Y1 - rm.Y0,
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), sourceMap = p.Seed.ToString(),
                blocks = new ushort[W * H], buildings = new List<BlueprintBuilding>(), items = new List<BlueprintItem>()
            };
            for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
                f.blocks[rx * H + ry] = snap.blocks[(rm.IX0 + rx) * 1024 + rm.Floor + ry];
            if (!string.IsNullOrEmpty(snap.fluidsBase64))
            {
                try
                {
                    byte[] fl = Convert.FromBase64String(snap.fluidsBase64);
                    if (fl.Length == 1024 * 1024)
                    {
                        var fv = new byte[W * H]; bool any = false;
                        for (int rx = 0; rx < W; rx++) for (int ry = 0; ry < H; ry++)
                        { byte b = fl[(rm.IX0 + rx) * 1024 + rm.Floor + ry]; fv[rx * H + ry] = b; if (b != 0) any = true; }
                        if (any) f.fluidsBase64 = Convert.ToBase64String(fv);
                    }
                } catch (FormatException) { }
            }

            if (snap.buildings != null) foreach (CU_ServerPilot.MapSave.BuildingSave s in snap.buildings)
            {
                if (s == null) continue;
                bool inside = false;
                if (s.blockX.HasValue && s.blockY.HasValue) inside = s.blockX.Value >= rm.X0 && s.blockX.Value < rm.X1 && s.blockY.Value >= rm.Y0 && s.blockY.Value < rm.Y1;
                if (!inside) { int tx = (int)Math.Floor(s.x + 512f), ty = (int)Math.Floor(s.y + 512f); inside = tx >= rm.IX0 && tx < rm.IX1 && ty >= rm.Floor && ty < rm.IY1; }
                if (!inside) continue;
                BlueprintBuilding b = JsonConvert.DeserializeObject<BlueprintBuilding>(JsonConvert.SerializeObject(s));
                b.x += 512f - rm.IX0; b.y += 512f - rm.Floor;
                if (b.blockX.HasValue) b.blockX = b.blockX.Value - rm.IX0;
                if (b.blockY.HasValue) b.blockY = b.blockY.Value - rm.Floor;
                if (b.climbPointX != null) for (int i = 0; i < b.climbPointX.Length; i++) b.climbPointX[i] += 512f - rm.IX0;
                if (b.climbPointY != null) for (int i = 0; i < b.climbPointY.Length; i++) b.climbPointY[i] += 512f - rm.Floor;
                f.buildings.Add(b);
            }

            if (snap.items != null && snap.items.Count > 0)
            {
                int n = snap.items.Count; bool[] take = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    CU_ServerPilot.MapSave.ItemSave it = snap.items[i]; if (it == null) continue;
                    int tx = (int)Math.Floor(it.x + 512f), ty = (int)Math.Floor(it.y + 512f);
                    if (tx >= rm.IX0 && tx < rm.IX1 && ty >= rm.Floor && ty < rm.IY1) take[i] = true;
                }
                bool changed = true;
                while (changed) { changed = false; for (int i = 0; i < n; i++) { int? par = snap.items[i] == null ? null : snap.items[i].parentIndex; if (!take[i] && par.HasValue && par.Value >= 0 && par.Value < n && take[par.Value]) { take[i] = true; changed = true; } } }
                var mapOldNew = new Dictionary<int, int>(); int k = 0; for (int i = 0; i < n; i++) if (take[i]) mapOldNew[i] = k++;
                for (int i = 0; i < n; i++) if (take[i])
                {
                    BlueprintItem b = JsonConvert.DeserializeObject<BlueprintItem>(JsonConvert.SerializeObject(snap.items[i]));
                    // Room files store entity positions relative to this room's interior origin.
                    // ShiftItem adds (destIX0-512, destFloor-512) when placing; omitting this
                    // made loose items disappear far outside every room after auto-apply.
                    b.x += 512f - rm.IX0;
                    b.y += 512f - rm.Floor;
                    int? oldP = b.parentIndex; b.parentIndex = oldP.HasValue && mapOldNew.ContainsKey(oldP.Value) ? mapOldNew[oldP.Value] : (int?)null;
                    f.items.Add(b);
                }
            }
            return f;
        }

        public static string SaveRoom(ArenaPlan p, string roomName, out bool ok)
        {
            ok = false;
            try
            {
                RoomBlueprintFile f = CaptureRoom(p, roomName);
                if (f == null) return "尚未生成世界或找不到房间 " + roomName;
                Directory.CreateDirectory(RoomDirectory);
                string path = Path.Combine(RoomDirectory, f.name + ".json");
                File.WriteAllText(path, JsonConvert.SerializeObject(f, Formatting.None), new UTF8Encoding(false));
                ok = true;
                int nb = f.buildings.Count, ni = f.items.Count, nc = 0; foreach (ushort b in f.blocks) if (b != 0) nc++;
                string msg = f.name + " 已保存: " + nc + " 块, " + nb + " 建筑, " + ni + " 物品" + (f.fluidsBase64 != null ? " " + "含液体" : "");
                RandomRoomsPlugin.Log.LogInfo("[CU_ServerPilot] [RoomBlueprint] " + msg + " -> " + path);
                return msg;
            }
            catch (Exception e) { return "保存 " + roomName + " 失败: " + e.Message; }
        }
    }
}
