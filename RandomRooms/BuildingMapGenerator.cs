using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CU_RandomRooms
{
    /// <summary>
    /// Deterministic blank BUILDING MAP (2026-12-20).
    /// 19 enclosed rooms only: Blue spawn, Red spawn, one spectator lounge, and 4 each
    /// of Small / Normal / Large / Huge. No maze links, ropes, vents or thematic props.
    /// Each authoring room is a plain steel+alloy shell with Air interior, ready to decorate by hand.
    /// v0.21: zero automatically generated entities. No lamps: light placement is authored by hand.
    /// </summary>
    public static class BuildingMapGenerator
    {
        public const string SaveName = "building_map_blank";
        public const int DesignRooms = 16;
        // v0.23: no XXL. Six columns; the old S1..S4/M1..M4 keep their centre positions,
        // and two new shapes sit on the far left/right of the Small and Normal rows.
        static readonly int[] Centers = { 302, 442, 582, 722 };
        static readonly string[] SlotNames = { "S5", "S1", "S2", "S3", "S4", "S6", "M5", "M1", "M2", "M3", "M4", "M6", "L1", "L2", "L3", "L4" };
        static readonly string[] SlotTiers = { "SmallWide", "Small", "Small", "Small", "Small", "SmallTall", "NormalWide", "Normal", "Normal", "Normal", "Normal", "NormalTall", "Large", "Large", "Large", "Large" };
        static readonly int[] SlotW = { 36, 28, 28, 28, 28, 28, 56, 44, 44, 44, 44, 44, 64, 64, 64, 64 };
        static readonly int[] SlotH = { 24, 24, 24, 24, 24, 32, 36, 36, 36, 36, 36, 44, 52, 52, 52, 52 };
        static readonly int[] SlotX = { 162, 302, 442, 582, 722, 862, 162, 302, 442, 582, 722, 862, 302, 442, 582, 722 };
        static readonly int[] SlotFloor = { 160, 160, 160, 160, 160, 160, 334, 334, 334, 334, 334, 334, 506, 506, 506, 506 };

        public static string SizeLabel(string tier)
        {
            if (tier == "Small") return "小";
            if (tier == "SmallWide") return "小·宽";
            if (tier == "SmallTall") return "小·高";
            if (tier == "Normal") return "中";
            if (tier == "NormalWide") return "中·宽";
            if (tier == "NormalTall") return "中·高";
            if (tier == "Large") return "大";
            if (tier == "XXL") return "特大(旧)";
            if (tier == "Spawn") return "出生点";
            if (tier == "Lounge") return "观战区";
            return tier ?? "";
        }

        static RoomInfo Add(ArenaPlan p, string name, string tier, int cx, int cy, int w, int h, int col, int row)
        {
            int x0 = cx - w / 2, y0 = cy - h / 2;
            var rm = new RoomInfo { Id = p.Rooms.Count, X0 = x0, Y0 = y0, X1 = x0 + w, Y1 = y0 + h, Col = col, Row = row, Name = name, Tier = tier, Theme = "" };
            for (int x = rm.X0; x < rm.X1; x++)
                for (int y = rm.Y0; y < rm.Y1; y++)
                {
                    int d = Math.Min(Math.Min(x - rm.X0, rm.X1 - 1 - x), Math.Min(y - rm.Y0, rm.Y1 - 1 - y));
                    p.Blocks[x * ArenaPlan.Size + y] = d == 0 ? ArenaGenerator.Steel : (d == 1 ? ArenaGenerator.Alloy : ArenaGenerator.Air);
                }
            p.Rooms.Add(rm);
            return rm;
        }

        static RoomInfo AddRect(ArenaPlan p, string name, string tier, int x0, int y0, int x1, int y1, int col, int row)
        {
            return Add(p, name, tier, (x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, col, row);
        }

        public static ArenaPlan Generate()
        {
            var p = new ArenaPlan { Seed = 0, HallCol = -1 };
            for (int i = 0; i < p.Blocks.Length; i++) p.Blocks[i] = ArenaGenerator.InfiniteRock;
            // Keep the standard bottom void strip, so this has the same world vertical conventions.
            for (int x = 0; x < ArenaPlan.Size; x++) for (int y = 0; y < ArenaGenerator.BottomVoid; y++) p.Blocks[x * ArenaPlan.Size + y] = ArenaGenerator.Air;

            // Special rooms keep their long-standing rectangles; now spawn rooms sit at y center 440.
            p.Blue = AddRect(p, "BlueSpawn", "Spawn", 28, 427, 124, 453, 0, 0);
            p.Red = AddRect(p, "RedSpawn", "Spawn", 900, 427, 996, 453, 1, 0);
            p.Hall = AddRect(p, "AuthorLounge", "Lounge", 8, 928, 1016, 1016, 0, 0);

            // Four tidy tiers, bottom to top. All four rooms in a row share a centre line and
            // four columns share the same x centres. Max outer width 116, max outer height 80.
            // v0.23: 6 Small-family (4 Small + SmallWide + SmallTall), 6 Normal-family
            // (4 Normal + NormalWide + NormalTall), 4 Large. Each row shares its floor line.
            // Old S1..S4/M1..M4/L1..L4 stay at their familiar centres. No XXL, no XL here.
            for (int i = 0; i < SlotNames.Length; i++)
            {
                int cy = SlotFloor[i] - 2 + SlotH[i] / 2;
                int col = i < 6 ? i : (i < 12 ? i - 6 : i - 12);
                int row = i < 6 ? 0 : (i < 12 ? 1 : 2);
                Add(p, SlotNames[i], SlotTiers[i], SlotX[i], cy, SlotW[i], SlotH[i], col, row);
            }

            // Pure authoring canvas: no automatic lamps, no prefabs, no decor blocks.
            // Every light and piece of furniture is placed by 理鱼 in this map and saved separately.
            p.Loot.Clear(); p.DecorCells = 0; foreach (RoomInfo rm in p.Rooms) rm.Theme = "";
            return p;
        }

        /// <summary>Used by the UI/manifest code: the 16 design rooms, bottom-to-top and left-to-right.</summary>
        public static List<RoomInfo> AuthoringRooms(ArenaPlan p)
        {
            var list = new List<RoomInfo>();
            for (int i = 3; i < p.Rooms.Count; i++) list.Add(p.Rooms[i]);
            return list;
        }

        public static bool Verify(ArenaPlan p, out string detail)
        {
            detail = "";
            if (p == null || p.Rooms.Count != 19) { detail = "room count != 19"; return false; }
            var count = new Dictionary<string, int>();
            for (int i = 0; i < p.Rooms.Count; i++)
            {
                RoomInfo r = p.Rooms[i];
                if (r.X0 < 0 || r.Y0 < 0 || r.X1 > ArenaPlan.Size || r.Y1 > ArenaPlan.Size || r.Width <= 0 || r.Height <= 0) { detail = "room out of bounds: " + r.Name; return false; }
                for (int j = 0; j < i; j++)
                {
                    RoomInfo q = p.Rooms[j];
                    if (r.X0 < q.X1 && q.X0 < r.X1 && r.Y0 < q.Y1 && q.Y0 < r.Y1) { detail = "room overlap: " + r.Name + "/" + q.Name; return false; }
                }
                if (i >= 3)
                {
                    int n; count.TryGetValue(r.Tier, out n); count[r.Tier] = n + 1;
                    for (int x = r.IX0; x < r.IX1; x++) for (int y = r.Floor; y < r.IY1; y++)
                        if (p.Blocks[x * ArenaPlan.Size + y] != ArenaGenerator.Air) { detail = "authoring room not blank: " + r.Name + " at " + x + "," + y; return false; }
                }
            }
            var expect = new Dictionary<string, int> { { "Small", 4 }, { "SmallWide", 1 }, { "SmallTall", 1 }, { "Normal", 4 }, { "NormalWide", 1 }, { "NormalTall", 1 }, { "Large", 4 } };
            foreach (var kv in expect) { int n; count.TryGetValue(kv.Key, out n); if (n != kv.Value) { detail = "tier " + kv.Key + " count " + n + " != " + kv.Value; return false; } }
            if (p.Links.Count != 0 || p.Ropes.Count != 0 || p.Vents.Count != 0 || p.Fences.Count != 0) { detail = "authoring map must be disconnected and plain"; return false; }
            // v0.21: the authoring map must contain ZERO auto entities (in particular zero lamps).
            if (p.Loot.Count != 0) { detail = "authoring map must have no automatic lamps/entities, got " + p.Loot.Count; return false; }
            detail = "rooms=19 (2 spawn + 1 lounge + 4 Small + SmallWide + SmallTall + 4 Normal + NormalWide + NormalTall + 4 Large); blank shells; automatic lamps=0";
            return true;
        }

        /// <summary>Room-boundary manifest for slicing a saved building map into 16 room templates.
        /// Coordinates are tile indices in the 1024x1024 block array (y grows upward), x1/y1 exclusive.
        /// World position of a tile's lower-left corner is (tile - 512).</summary>
        public static string ManifestJson(ArenaPlan p)
        {
            var c = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            sb.Append("{\n  \"schema\": \"cu_building_map_rooms/v1\",\n  \"saveName\": \"").Append(SaveName).Append("\",\n");
            sb.Append("  \"width\": 1024, \"height\": 1024, \"tileToWorldOffset\": -512,\n");
            sb.Append("  \"note\": \"x0/y0 inclusive; x1/y1 exclusive tile indices. Author room interiors are [innerX0..innerX1-1] x [floor..innerY1-1]. Blank canvas = 16 author rooms (6 Small-family, 6 Normal-family, 4 Large; no XXL).\",\n  \"rooms\": [\n");
            for (int i = 0; i < p.Rooms.Count; i++)
            {
                RoomInfo r = p.Rooms[i];
                sb.Append("    {\"id\":").Append(r.Id)
                  .Append(",\"name\":\"").Append(r.Name)
                  .Append("\",\"tier\":\"").Append(r.Tier)
                  .Append("\",\"label\":\"").Append(SizeLabel(r.Tier))
                  .Append("\",\"authorRoom\":").Append(i >= 3 ? "true" : "false")
                  .Append(",\"row\":").Append(r.Row).Append(",\"col\":").Append(r.Col)
                  .Append(",\"x0\":").Append(r.X0).Append(",\"y0\":").Append(r.Y0).Append(",\"x1\":").Append(r.X1).Append(",\"y1\":").Append(r.Y1)
                  .Append(",\"floor\":").Append(r.Floor).Append(",\"innerX0\":").Append(r.IX0).Append(",\"innerY1\":").Append(r.IY1)
                  .Append(",\"outerW\":").Append(r.X1 - r.X0).Append(",\"outerH\":").Append(r.Y1 - r.Y0)
                  .Append(",\"centerWorldX\":").Append(((r.X0 + r.X1 - 1024) * 0.5).ToString(c))
                  .Append(",\"centerWorldY\":").Append(((r.Y0 + r.Y1 - 1024) * 0.5).ToString(c)).Append("}");
                if (i < p.Rooms.Count - 1) sb.Append(',');
                sb.Append('\n');
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }
    }
}
