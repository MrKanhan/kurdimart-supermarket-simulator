using System;
using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Every material of the city and store. Ground, walls, floors, wood, metal and cardboard use the
    /// realistic CC0 PBR textures (KMRealistic); small colored parts stay plain colors.
    /// </summary>
    internal static class KMPalette
    {
        static readonly Dictionary<string, Material> s_Cache = new Dictionary<string, Material>();

        public static void Reset()
        {
            s_Cache.Clear();
            s_Sets.Clear();
        }

        static Material Get(string key, Func<Material> make)
        {
            if (!s_Cache.TryGetValue(key, out var material) || material == null)
            {
                material = make();
                s_Cache[key] = material;
            }
            return material;
        }

        static Material Solid(string name, string hex, float smoothness = 0.25f, float metallic = 0f) =>
            Get(name, () => KMMaterials.Solid(name, KMUtil.Hex(hex), smoothness, metallic));

        static readonly Dictionary<string, KMRealistic.Pbr> s_Sets = new Dictionary<string, KMRealistic.Pbr>();

        static KMRealistic.Pbr Set(string id, bool ground = false)
        {
            if (!s_Sets.TryGetValue(id, out var set) || set.Albedo == null)
            {
                set = KMRealistic.Load(id, ground);
                s_Sets[id] = set;
            }
            return set;
        }

        /// <summary>Realistic material; falls back to a plain color if the texture set is missing.</summary>
        static Material Pbr(string name, string id, float tileMeters, string tint = "#FFFFFF", float smoothness = 1f,
            float normal = 1f, bool ground = false) =>
            Get(name, () =>
            {
                var set = Set(id, ground);
                return set.IsValid
                    ? KMMaterials.Pbr(name, set, tileMeters, KMUtil.Hex(tint), smoothness, normal)
                    : KMMaterials.Solid(name, KMUtil.Hex(tint), 0.2f);
            });

        // ---------- ground ----------
        public static Material Asphalt => Pbr("asphalt", KMRealistic.Asphalt, 4.2f, "#FFFFFF", 0.9f, 1f, true);
        public static Material Pavers => Pbr("pavers", KMRealistic.Pavers, 2f, "#FFFFFF", 0.9f, 1f, true);
        public static Material Grass => Pbr("grass", KMRealistic.Grass, 2.5f, "#E8F0D8", 0.7f, 1f, true);
        public static Material Dirt => Pbr("dirt", KMRealistic.Dirt, 4f, "#FFFFFF", 1f, 1f, true);
        public static Material Roof => Pbr("roof", KMRealistic.Bitumen, 8f, "#B8B4AE", 0.8f);
        public static Material Curb => Pbr("curb", KMRealistic.Concrete, 1.8f, "#E4E1DA", 0.8f);
        public static Material MarkWhite => Solid("mark_white", "#F7F7F2", 0.3f);
        public static Material MarkYellow => Solid("mark_yellow", "#F5C518", 0.3f);
        public static Material MarkPink => Solid("mark_pink", "#F0759B", 0.3f);

        // ---------- buildings ----------
        static readonly (string name, string hex)[] s_Facades =
        {
            ("cream", "#EDE3CF"), ("peach", "#E8C6A8"), ("pink", "#DDB9AF"), ("mint", "#C9D8C5"),
            ("sky", "#C6D4DE"), ("lilac", "#D2CAD6"), ("sand", "#DCC69C"), ("terracotta", "#C98B6E")
        };

        /// <summary>Which realistic surface each facade color gets (limestone, plaster or brick) and its size.</summary>
        static (string id, float meters) FacadeSurface(string name) => name switch
        {
            "cream" => (KMRealistic.Sandstone, 3f),
            "sand" => (KMRealistic.Sandstone, 3f),
            "terracotta" => (KMRealistic.RedBrick, 1.4f),
            _ => (KMRealistic.Stucco, 2f)
        };

        public static int FacadeCount => s_Facades.Length;

        public static Material Facade(int index)
        {
            var (name, hex) = s_Facades[Mod(index, s_Facades.Length)];
            return Get("facade_" + name, () =>
            {
                var material = KMMaterials.Textured("facade_" + name, KMTextures.Facade(name, KMUtil.Hex(hex)), 3f, 0.15f);
                KMMaterials.SmoothnessFromAlbedoAlpha(material);
                var (id, meters) = FacadeSurface(name);
                KMMaterials.AddDetail(material, Set(id), 3f / meters, KMTextures.FacadeMask());
                return material;
            });
        }

        public static Material FacadePlain(int index)
        {
            var (name, hex) = s_Facades[Mod(index, s_Facades.Length)];
            var (id, meters) = FacadeSurface(name);
            // Brick and limestone keep their own color; plaster takes the facade color.
            var tint = id == KMRealistic.Stucco ? hex : "#F4EEE6";
            return Pbr("wall_" + name, id, meters, tint, 0.6f);
        }

        static readonly string[] s_Awnings = { "#E8484F", "#1E8C4E", "#2F7FD8", "#F2B705", "#F7F7F2", "#F08C2E" };

        public static int AwningCount => s_Awnings.Length;
        public static Material Awning(int index) => Solid("awning_" + Mod(index, s_Awnings.Length), s_Awnings[Mod(index, s_Awnings.Length)], 0.2f);

        public static Material Trim => Solid("trim_white", "#F4F1EA", 0.3f);
        public static Material Glass => Get("glass", () => KMMaterials.Glass("glass", KMUtil.Hex("#BFE6F2"), 0.32f));
        public static Material ShopWindow => Solid("shop_window", "#1F3A4D", 0.85f);
        public static Material Door => Pbr("door_wood", KMRealistic.Oak, 1.8f, "#8F6A4C", 0.8f);
        public static Material Dark => Solid("dark", "#2B2F33", 0.3f);
        public static Material Metal => Pbr("metal", KMRealistic.BrushedMetal, 1f, "#D4D8DC", 1f, 0.6f);
        public static Material WaterTank => Solid("water_tank", "#3C7DD9", 0.5f);
        public static Material Concrete => Pbr("concrete", KMRealistic.Concrete, 1.8f, "#D2CFC8", 0.8f);

        // ---------- street furniture and nature ----------
        public static Material LampPole => Pbr("lamp_pole", KMRealistic.BrushedMetal, 1f, "#5A6066", 0.8f, 0.5f);
        public static Material LampGlow => Get("lamp_glow", () => KMMaterials.Emissive("lamp_glow", KMUtil.Hex("#FFF1C9"), 2.5f));
        public static Material Wood => Pbr("wood", KMRealistic.Oak, 1.8f, "#C79B70", 0.8f);
        public static Material Trunk => Solid("trunk", "#7A4E2D", 0.1f);

        static readonly string[] s_Leaves = { "#4CAF50", "#3E9142", "#69BF4A" };
        public static Material Leaves(int index) => Solid("leaves_" + Mod(index, 3), s_Leaves[Mod(index, 3)], 0.1f);

        public static Material Water => Get("fountain_water", () => KMMaterials.Glass("fountain_water", KMUtil.Hex("#5BC0EB"), 0.75f));

        static readonly string[] s_Cars = { "#E03131", "#1C7ED6", "#F2B705", "#F1F3F5", "#12B886", "#F76707", "#7048E8" };
        public static int CarCount => s_Cars.Length;
        public static Material Car(int index) => Solid("car_" + Mod(index, s_Cars.Length), s_Cars[Mod(index, s_Cars.Length)], 0.6f, 0.2f);
        public static Material Tire => Solid("tire", "#1E1F22", 0.2f);
        public static Material CarGlass => Solid("car_glass", "#24384A", 0.9f);

        // ---------- the store ----------
        public static Material StoreFloor => Pbr("store_floor", KMRealistic.StoreTiles, 1.9f, "#F7F5F0", 1f);
        public static Material StoreWallInside => Pbr("store_wall_inside", KMRealistic.WallPaint, 3f, "#FFFDF6", 0.7f, 0.5f);
        public static Material StoreGreen => Solid("store_green", "#1E8C4E", 0.3f);
        public static Material StoreWhite => Solid("store_white", "#FAFAF7", 0.3f);
        public static Material SignYellow => Solid("sign_yellow", "#F2B705", 0.35f);
        public static Material Ceiling => Pbr("ceiling", KMRealistic.CeilingTiles, 1.2f, "#FFFFFF", 0.6f);
        public static Material LightPanel => Get("light_panel", () => KMMaterials.Emissive("light_panel", KMUtil.Hex("#FFFDF5"), 1.6f));
        public static Material ShelfMetal => Solid("shelf_metal", "#E9ECEF", 0.45f, 0.2f);
        public static Material PriceStrip => Solid("price_strip", "#FFD43B", 0.3f);
        public static Material CounterTop => Solid("counter_top", "#D9D4C7", 0.5f);
        public static Material RegisterBody => Solid("register_body", "#2E3338", 0.4f);
        public static Material RegisterScreen => Get("register_screen", () => KMMaterials.Emissive("register_screen", KMUtil.Hex("#7FD1F5"), 1.2f));
        public static Material Pallet => Pbr("pallet_wood", KMRealistic.Oak, 1.2f, "#D9BE95", 0.6f);
        public static Material TrashBin => Pbr("trash_bin", KMRealistic.BrushedMetal, 1f, "#6E767D", 0.8f, 0.5f);
        public static Material FridgeBody => Solid("fridge_body", "#EEF1F4", 0.55f, 0.15f);
        public static Material FridgeInside => Solid("fridge_inside", "#DCE3EA", 0.4f, 0.1f);
        public static Material FridgeTrim => Solid("fridge_trim", "#1C6FB8", 0.4f);
        public static Material FridgeGlow => Get("fridge_glow", () => KMMaterials.Emissive("fridge_glow", KMUtil.Hex("#E8F4FF"), 2.2f));
        public static Material FridgeGlass => Get("fridge_glass", () => KMMaterials.Glass("fridge_glass", KMUtil.Hex("#DDF0FA"), 0.14f));
        public static Material Rubber => Solid("rubber", "#1F2326", 0.2f);
        public static Material DeskWood => Pbr("desk_wood", KMRealistic.Oak, 1.8f, "#A8805C", 0.9f);
        public static Material SignOpen => Solid("sign_open", "#2B8A3E", 0.4f);
        public static Material SignClosed => Solid("sign_closed", "#C92A2A", 0.4f);
        public static Material DropZone => Solid("drop_zone", "#F2B705", 0.3f);

        // ---------- products and boxes ----------
        public static Material Cardboard => Pbr("cardboard", KMRealistic.Cardboard, 0.6f, "#FFFFFF", 0.8f);
        public static Material CardboardInside => Solid("cardboard_inside", "#B08452", 0.1f);
        public static Material Tape => Solid("box_tape", "#A97C4D", 0.4f);
        public static Material BottlePlastic => Get("bottle_plastic", () => KMMaterials.Glass("bottle_plastic", KMUtil.Hex("#B9E3F5"), 0.6f));
        public static Material CapWhite => Solid("cap_white", "#F8F9FA", 0.5f);
        public static Material CanSilver => Solid("can_silver", "#C9CED4", 0.7f, 0.8f);
        public static Material Label(string name, Color color) => Get("label_" + name, () => KMMaterials.Solid("label_" + name, color, 0.35f));

        static int Mod(int value, int count) => ((value % count) + count) % count;
    }
}
