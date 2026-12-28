using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine;

namespace CU_ServerPilot;

// Host-authoritative four-gun / wearables pack. All data is registered with CUCoreLib so
// vanilla Together clients receive it through the normal custom item snapshot.
public static class GunGearPack
{
    public static readonly string[] GunIds = { "ak101skp", "as_val", "m4a1", "m4car" };
    public const string LinerId = "liner_full";
    public static readonly string[] GearIds = { "tachelmet", "platecarrier", "blackpack", "fishcoat", "fishpants", "fishboots",
        LinerId, "earmuffs" };
    private static AudioClip[] _fireClips = new AudioClip[GunIds.Length];
    private static AudioClip _silentCycle;
    private static readonly Dictionary<string, Vector2> _heldOffsets = new Dictionary<string, Vector2>();
    // 0.27.7: measured from the user's 1080p AS VAL screenshot.  The sprite centre sits at the
    // hand-slot anchor, while the visible forearm/glove art is left and BELOW that anchor.
    // Common world-space art correction for all four guns (same hand/slot artwork).
    public static readonly Vector2 HandArtOffset = new Vector2(-1.400f, -1.744f); // 0.27.8: 再向左 0.245 world
    // 0.27.17: user's Gun Grip Lab exports are SCREEN/world-axis offsets from the hand-slot origin
    // (dx right +, dy up +).  item.transform.localPosition uses the right-aim InventorySlot basis.
    // Measured on user-confirmed right-facing/right direction state: parentLossy.x=-1, parentEuler=356.6 deg ->
    // M = R(-3.4 deg) * diag(-1,1), columns localX=(-.998,+.059), localY=(+.059,+.998).
    // User confirmed 0.27.18 direction feels right; previous values were from the wrong-axis attempts.
    // 0.27.21 previous export: cu_gun_grip_offsets (4).json (superseded by 0.27.21 extreme test).
    // These are the user's screen-axis offsets (right +, up +), inverse-mapped below to the measured right-facing slot basis.
    // 0.27.28: export cu_gun_grip_offsets (12).json exportedAt 2026-12-28T14:00:54.170Z
    // Latest per-gun screen offsets; direction basis unchanged.
    private static readonly Dictionary<string, Vector2> ImportedScreenOffsets = new Dictionary<string, Vector2>
    {
        { "ak101skp", new Vector2(0.442f, -0.49f) },
        { "as_val",   new Vector2(0.369f, -0.243f) },
        { "m4a1",     new Vector2(0.252f, -0.316f) },
        { "m4car",    new Vector2(-0.243f, -0.738f) },
    };
    private const float SlotAimRightDegrees = -3.4f;
    private static Vector2 ScreenOffsetToLocal(Vector2 d)
    {
        float rad = SlotAimRightDegrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        // M = [[-c,-s],[-s,c]]; local = M^T d.
        return new Vector2(-c * d.x - s * d.y, -s * d.x + c * d.y);
    }
    private static bool _registered;
    private static bool _reportedGlobal;
    private static bool _attempted;
    private static Assembly _asm;
    private static string[] _resources;

    public static void Init(Plugin plugin)
    {
        try
        {
            _asm = typeof(GunGearPack).Assembly;
            _resources = _asm.GetManifestResourceNames();
            RegisterAll();
            GunSoundNet.Install();
            GunFireSafety.Install();
            Plugin.Log.LogInfo("[CU_ServerPilot] GunGearPack registered " + GunIds.Length + " guns + " + GearIds.Length + " wearable ids (earmuffs uses the vanilla item).");
        }
        catch (Exception e) { Plugin.Log.LogError("[CU_ServerPilot] GunGearPack.Init failed: " + e); }
    }

    public static void Update()
    {
        // CU_ServerPilot loads before CUCoreLib alphabetically. Register on the first Update,
        // after every plugin Awake (including CUCoreLib's Harmony setup) has completed.
        if (!_attempted) { _attempted = true; Init(null); }
        if (_registered) GunSoundNet.Update();
        if (_reportedGlobal || !_registered) return;
        try
        {
            if (Item.GlobalItems == null) return;
            _reportedGlobal = true;
            int guns = GunIds.Count(x => Item.GlobalItems.ContainsKey(x));
            int gear = GearIds.Count(x => Item.GlobalItems.ContainsKey(x));
            Plugin.Log.LogInfo("[CU_ServerPilot] GunGearPack in Item.GlobalItems: guns=" + guns + "/" + GunIds.Length + ", gear=" + gear + "/" + GearIds.Length);
        }
        catch { }
    }

    private static byte[] ReadRes(string fileSuffix)
    {
        string hit = _resources.FirstOrDefault(n => n.EndsWith(fileSuffix, StringComparison.OrdinalIgnoreCase));
        if (hit == null) { Plugin.Log.LogWarning("[CU_ServerPilot] embedded resource missing: " + fileSuffix); return null; }
        using (Stream s = _asm.GetManifestResourceStream(hit))
        {
            if (s == null) return null;
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }
    }

    private static Sprite LoadSprite(string fileSuffix, string name)
    {
        byte[] png = ReadRes(fileSuffix);
        if (png == null) return null;
        try
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.name = name + "_tex";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            if (!tex.LoadImage(png, false)) { Plugin.Log.LogWarning("[CU_ServerPilot] sprite decode failed: " + fileSuffix); return null; }
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 8f, 0, SpriteMeshType.FullRect);
            sp.name = name;
            return sp;
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] sprite build failed " + fileSuffix + ": " + e.Message); return null; }
    }

    internal static AudioClip LoadClip(string fileSuffix, string name)
    {
        byte[] raw = ReadRes(fileSuffix);
        if (raw == null || raw.Length < 16) return null;
        try
        {
            int n = raw.Length / 4;
            var data = new float[n];
            Buffer.BlockCopy(raw, 0, data, 0, n * 4);
            var clip = AudioClip.Create(name, n, 1, 48000, false);
            clip.SetData(data, 0);
            return clip;
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] audio build failed " + fileSuffix + ": " + e.Message); return null; }
    }

    private static void RegisterAll()
    {
        if (_registered) return;
        _silentCycle = AudioClip.Create("cusp_silent_cycle", 1024, 1, 48000, false);
        if (_silentCycle != null) _silentCycle.SetData(new float[1024], 0);
        // 0.26.0: bigger world sprites (+20%), higher-res pixel art (2x source), gentler recoil.
        RegisterGun("ak101skp", "AK101SKP 突击步枪", "7.62 风格的全自动步枪：伤害偏高，精度与后坐力控制稍差。使用原版步枪弹匣（30发），永不卡壳。",
            "ak101skp.png", "AK101skp.f32", 6.20f, 221f, 13.5f, 71.5f, 36.0f,
            140f, 105f, 0.100f, 0.030f, 0.48f, 1.35f, 2.6f, 420f, true);
        RegisterGun("as_val", "AS VAL 消音突击步枪", "一体消音的近战重步枪：安静、单发威力最高，射速已强化；近距离爆发强，但有约1.5%卡壳率。使用原版步枪弹匣（30发）。",
            "as_val.png", "ASVAL.f32", 5.90f, 209f, 22f, 71.5f, 43.0f,
            152f, 132f, 0.078f, 0.015f, 0.28f, 0.28f, 2.1f, 460f, false);
        RegisterGun("m4a1", "M4A1 突击步枪", "射速与精度均衡的标准全自动步枪，控枪舒服但单发伤害略低。使用原版步枪弹匣（30发），永不卡壳。",
            "m4a1.png", "M4A1.f32", 6.20f, 221f, 29f, 81.5f, 55.0f,
            124f, 86f, 0.082f, 0.013f, 0.32f, 1.25f, 2.2f, 380f, true);
        RegisterGun("m4car", "M4CAR 短管卡宾枪", "短枪管近战卡宾：持续射速已削弱，单发压制力与散布仍在，中距乏力。使用原版步枪弹匣（30发），永不卡壳。",
            "m4car.png", "M4CAR.f32", 5.50f, 199f, 32f, 84.5f, 66.5f,
            112f, 78f, 0.105f, 0.038f, 0.20f, 1.40f, 1.9f, 340f, true);

        RegisterOldGear();
        RegisterLinerAndEarplugs();
        InstallLinerArmorPatch();
        _registered = true;
        try { ItemCatalog.AddExtraItems(GunIds.Concat(GearIds)); } catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] ItemCatalog add extra failed: " + e.Message); }
    }

    public static bool TryGetHeldOffset(string id, out Vector2 offset)
    {
        if (id == null) { offset = default(Vector2); return false; }
        return _heldOffsets.TryGetValue(id, out offset);
    }

    public static int GunIndex(string id)
    {
        for (int i = 0; i < GunIds.Length; i++) if (GunIds[i] == id) return i;
        return -1;
    }

    public static AudioClip FireClip(int index)
    {
        if (index < 0 || index >= _fireClips.Length) return null;
        return _fireClips[index];
    }

    public static float FireVolume(int index)
    {
        // v0.27: every clip is peak-normalized to 0.995; keep AS VAL only slightly restrained.
        switch (index) { case 0: return 1.00f; case 1: return 1.00f; case 2: return 1.00f; case 3: return 1.00f; default: return 1.00f; }
    }

    private static void RegisterGun(string id, string name, string desc, string png, string f32, float worldW, float muzzlePxX, float muzzlePxY,
        float gripX, float gripY,
        float structure, float animal, float gas, float spread, float knock, float loud, float weight, float value, bool flash)
    {
        Sprite sp = LoadSprite(png, id);
        if (sp == null) return;
        AudioClip clip = LoadClip(f32, id + "_fire");
        int clipIndex = GunIndex(id);
        if (clipIndex >= 0) _fireClips[clipIndex] = clip;
        // 0.27.5: sprite pivot stays at center for vanilla-client compatibility. Move the held sprite
        // so the measured pistol-grip centre sits on the hand, then add the same offset to muzzle coordinates.
        float pixelToWorld = worldW / sp.texture.width;
        Vector2 defaultScreenOffset = new Vector2((sp.texture.width * 0.5f - gripX) * pixelToWorld, (gripY - sp.texture.height * 0.5f) * pixelToWorld)
            + HandArtOffset; // formula fallback (0.27.7), in screen/world axes
        Vector2 gripOffset = ScreenOffsetToLocal(defaultScreenOffset);
        Vector2 importedScreen;
        if (ImportedScreenOffsets.TryGetValue(id, out importedScreen))
        {
            gripOffset = ScreenOffsetToLocal(importedScreen); // 0.27.17: screen offset -> InventorySlot local axes (R83 inverse)
            Plugin.Log.LogInfo("[CU_ServerPilot] gun " + id + " grip: screen=(" + importedScreen.x.ToString("0.000") + "," + importedScreen.y.ToString("0.000") + ") -> local=(" + gripOffset.x.ToString("0.000") + "," + gripOffset.y.ToString("0.000") + ") [slot basis R(-3.4)*MirrorX, inverse applied]");
        }
        // 0.27.21: bullet origin must be the actual muzzle in the FINAL texture, expressed in gun-root
        // local units (Sprite.Create uses 8 pixels/unit). BarrelOffset is a child localPosition and is
        // scaled by the gun root's localScale, so do NOT feed it slot-local/world units or old offsets.
        Vector2 muzzleOffset = new Vector2((muzzlePxX - sp.texture.width * 0.5f) / 8f, (sp.texture.height * 0.5f - muzzlePxY) / 8f);
        _heldOffsets[id] = gripOffset;
        var info = new CustomItemInfo
        {
            fullName = name, description = desc, category = "utility", slotRotation = 0f,
            usable = true, usableWithLMB = true, autoAttack = true, destroyAtZeroCondition = false,
            weight = weight, value = (int)Math.Round(value), VisualOffset = gripOffset,
            Icon = sp, InventoryIconScale = 4.40f,
            SpriteScaleDimensions = new SpriteScaleDimensions(worldW * 8f, worldW * 8f * sp.texture.height / sp.texture.width, false),
            SpawnFrequency = 0,
            Gun = new GunProperties
            {
                AmmoType = GunScript.AmmoType.Rifle, FiringMode = GunScript.FiringMode.Auto, FeedType = GunScript.FeedType.Mag,
                MagCapacity = 30, ShotsPerFire = 1, DesiredGasTime = gas, VerticalSpread = spread, KnockBack = knock,
                StructureDamage = structure, AnimalDamage = animal, Loudness = loud,
                ConditionLossPerShot = 0f, JamChanceMultiplier = 0f, JamChanceOverride = id == "as_val" ? 0.015f : 0f,
                NormalSprite = sp, RackedSprite = sp, NormalSpriteNoMag = sp, RackedSpriteNoMag = sp,
                // Silence only the native auto fire sound (GunSoundNet plays the matched clip once per real shot).
                // Leave rack/unrack clips null so the original vanilla bolt/rack sounds are restored.
                FireSound = _silentCycle ?? clip, CustomRack = null, CustomUnrack = null,
                BarrelOffset = muzzleOffset, MuzzleOffset = muzzleOffset,
                MuzzleFlash = flash
            }
        };
        info.tags = "gun";
        ItemRegistry.Register(id, info);
        Translations.RegisterItemName(id, name);
        Plugin.Log.LogInfo("[CU_ServerPilot] gun " + id + " stats: structure=" + structure + " animal=" + animal + " gas=" + gas + " spread=" + spread + " knock=" + knock + " loud=" + loud + " weight=" + weight + " mag=30 rifle; jam=" + (id == "as_val" ? "0.015" : "0") + "; sprite=" + sp.texture.width + "x" + sp.texture.height + " worldW=" + worldW + " grip=(" + gripX + "," + gripY + ") visual=" + gripOffset + " muzzlePx=(" + muzzlePxX + "," + muzzlePxY + ") muzzleLocal=" + muzzleOffset + " handArt=" + HandArtOffset + " iconScale=4.4 audio=" + (clip != null) + (clip != null ? (" samples=" + clip.samples) : ""));
    }

    private static void RegisterOldGear()
    {
        RegisterGear("tachelmet", "战术头盔", "公司配发的战术头盔，头顶的硬壳能挡住大部分正面冲击。", "tachelmet.png",
            "helm", "Head", 2.333f, 0.35f, 0f, 0.30f, 8f, 0.6f, 280f, true, true);
        RegisterGear("platecarrier", "战术弹挂甲", "公司配发的沙色弹挂甲，正面三个弹匣袋。挡得住爪子和流弹，挡不住核废料。", "platecarrier.png",
            "outertorso", "UpTorso", 2.333f, 0.28f, -0.06f, 0.45f, 5f, 1.8f, 320f, true, true);
        RegisterGear("fishcoat", "灰色冲锋衣", "防风防泼水的灰色冲锋衣，内层有基础缓冲垫；可与弹挂甲叠穿。", "fishcoat.png",
            "coat", "UpTorso", 0.20f, 0.30f, 0f, 0f, 1f, 0.7f, 120f, false, true);
        RegisterGear("fishpants", "灰黑复合长裤", "耐刮的灰黑复合长裤，膝上内衬有少量缓冲。", "fishpants.png",
            "legs", "ThighF", 0.20f, 0.25f, 0f, 0f, 1f, 0.55f, 110f, false, true);
        RegisterGear("fishboots", "黑色硬胶靴", "黑色硬胶靴，鞋头防砸、湿滑地面更稳。", "fishboots.png",
            "feet", "FootF", 0.10f, 0.20f, 0.04f, 0f, 0f, 0.6f, 90f, false, true);

        Sprite bag = LoadSprite("blackpack.png", "blackpack");
        if (bag != null)
        {
            var b = new CustomItemInfo
            {
                fullName = "黑色双肩包", description = "低调耐磨的黑色双肩包，16格容量，可背在任意上身外层护甲之外。",
                category = "utility", slotRotation = 0f, wearable = true, wearableCanBeHeld = true,
                desiredWearLimb = "UpTorso", wearSlotId = "back", wearableArmor = 0.2f, wearableIsolation = 0.10f,
                wearableHitDurabilityLossMultiplier = 0f, destroyAtZeroCondition = false,
                wearableVisualOffset = 5, weight = 0.6f, value = 70, Icon = bag, WornSprite = bag,
                Container = new ContainerProperties { Capacity = 16f, MaxWeightPerItem = 4f, EncumbranceReduction = 1f, ItemsVisible = false },
                SpawnFrequency = 0
            };
            b.tags = "wearable";
            ItemRegistry.Register("blackpack", b);
            Translations.RegisterItemName("blackpack", "黑色双肩包");
            Plugin.Log.LogInfo("[CU_ServerPilot] gear blackpack registered (Capacity=16)");
        }
    }

    private static void RegisterGear(string id, string name, string desc, string png, string slot, string limb, float armor, float isolation,
        float jump, float hitLoss, float visualOffset, float weight, float value, bool metal, bool oldCloth)
    {
        Sprite sp = LoadSprite(png, id);
        if (sp == null) return;
        var info = new CustomItemInfo
        {
            fullName = name, description = desc, category = oldCloth && !metal ? "custom" : "utility", slotRotation = 0f,
            wearable = true, wearableCanBeHeld = true, desiredWearLimb = limb, wearSlotId = slot,
            wearableArmor = armor, wearableIsolation = isolation, jumpHeightMultChange = jump,
            wearableHitDurabilityLossMultiplier = hitLoss, destroyAtZeroCondition = false,
            wearableVisualOffset = (int)visualOffset, weight = weight, value = (int)Math.Round(value), Icon = sp, WornSprite = sp, SpawnFrequency = 0
        };
        if (slot == "outertorso")
            info.Container = new ContainerProperties { Capacity = 5f, MaxWeightPerItem = 2f, EncumbranceReduction = 0.5f, ItemsVisible = false };
        if (id == "tachelmet")
        {
            // keep the old helmet as a normal durability item
            info.destroyAtZeroCondition = true;
        }
        info.tags = "wearable";
        ItemRegistry.Register(id, info);
        Translations.RegisterItemName(id, name);
        Plugin.Log.LogInfo("[CU_ServerPilot] gear " + id + " registered: slot=" + slot + " limb=" + limb + " armor=" + armor + " iso=" + isolation);
    }

    private static void RegisterLinerAndEarplugs()
    {
        // 0.26.0: one full-body liner replaces the previous ten separately worn pieces.
        try
        {
            // Unconditional: this may run before Item.GlobalItems is populated; the name table is independent.
            Translations.RegisterItemName("earmuffs", "耳塞");
            Plugin.Log.LogInfo("[CU_ServerPilot] earmuffs: reuse vanilla earmuffs item; Chinese name=耳塞; hearing protection uses Body.HasHearingProtection.");
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] earmuffs setup failed: " + e.Message); }

        try
        {
            Sprite sp = LoadSprite("liner_chest.png", GunGearPack.LinerId);
            if (sp == null) return;
            var info = new CustomItemInfo
            {
                fullName = "抗冲击全身内衬",
                description = "一件式贴身全身抗冲击内衬，覆盖胸、腹和四肢（不含头），提供少量基础防护；可叠穿在冲锋衣和弹挂甲内，不扣耐久。",
                category = "custom", slotRotation = 0f, wearable = true, wearableCanBeHeld = true,
                desiredWearLimb = "UpTorso", wearSlotId = GunGearPack.LinerId,
                wearableArmor = 0.18f, wearableIsolation = 0f, wearableHitDurabilityLossMultiplier = 0f,
                destroyAtZeroCondition = false, wearableVisualOffset = 1,
                weight = 0.4f, value = 180, Icon = sp, WornSprite = sp, SpawnFrequency = 0
            };
            info.tags = "wearable";
            ItemRegistry.Register(GunGearPack.LinerId, info);
            Translations.RegisterItemName(GunGearPack.LinerId, "抗冲击全身内衬");
            Plugin.Log.LogInfo("[CU_ServerPilot] liner_full registered: one full-body liner, chest .18; armor postfix gives abdomen .18 / arms .12 / legs .14.");
        }
        catch (Exception e) { Plugin.Log.LogError("[CU_ServerPilot] liner_full setup failed: " + e); }
    }

    private static void InstallLinerArmorPatch()
    {
        try
        {
            MethodInfo target = AccessTools.Method(typeof(Limb), "GetArmorReduction");
            if (target == null) { Plugin.Log.LogWarning("[CU_ServerPilot] liner armor patch: Limb.GetArmorReduction was not found."); return; }
            var harmony = new Harmony("com.cuserverpilot.gungear.liner");
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(GunGearPack).GetMethod("LinerArmor_Postfix", BindingFlags.NonPublic | BindingFlags.Static)));
            var info = Harmony.GetPatchInfo(target);
            Plugin.Log.LogInfo("[CU_ServerPilot] liner armor patch installed: GetArmorReduction postfixes=" + (info != null && info.Postfixes != null ? info.Postfixes.Count : -1));
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] liner armor patch failed: " + e.Message); }
    }

    // The vanilla armour sum only knows the one limb that an item is worn on. A single
    // liner is worn on UpTorso (its native 0.18 is already in the sum); this postfix
    // extends that same protection to abdomen and all arms/legs without changing any
    // vanilla limbs or stacking multiple items. Head is intentionally left unprotected.
    private static void LinerArmor_Postfix(Limb __instance, ref float __result)
    {
        try
        {
            if (__instance == null || __instance.body == null) return;
            if (Item.GlobalItems == null || !Item.GlobalItems.ContainsKey(LinerId)) return;
            if (__instance.body.GetWearable(LinerId) == null) return;
            if (__instance.isHead) return;
            Limb[] limbs = __instance.body.limbs;
            if (limbs != null && limbs.Length > (int)Body.LimbNum.UpTorso && __instance == limbs[(int)Body.LimbNum.UpTorso]) return;
            if (limbs != null && limbs.Length > (int)Body.LimbNum.DownTorso && __instance == limbs[(int)Body.LimbNum.DownTorso]) __result += 0.18f;
            else if (__instance.isArm) __result += 0.12f;
            else if (__instance.isLegLimb) __result += 0.14f;
            else __result += 0.10f;
        }
        catch { }
    }
}
