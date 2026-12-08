using System;
using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>The colors of the stylized KurdiMart city and store (bright, warm, readable).</summary>
    internal static class KMPalette
    {
        static readonly Dictionary<string, Material> s_Cache = new Dictionary<string, Material>();

        public static void Reset() => s_Cache.Clear();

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

        // ---------- ground ----------
        public static Material Asphalt => Get("asphalt", () => KMMaterials.Textured("asphalt", KMTextures.Asphalt(), 4f, 0.1f));
        public static Material Pavers => Get("pavers", () => KMMaterials.Textured("pavers", KMTextures.Pavers(), 2f, 0.15f));
        public static Material Grass => Get("grass", () => KMMaterials.Textured("grass", KMTextures.Grass(), 4f, 0.05f));
        public static Material Dirt => Get("dirt", () => KMMaterials.Textured("dirt", KMTextures.Dirt(), 4f, 0.05f));
        public static Material Roof => Get("roof", () => KMMaterials.Textured("roof", KMTextures.Roof(), 4f, 0.1f));
        public static Material Curb => Solid("curb", "#C9C6BE", 0.2f);
        public static Material MarkWhite => Solid("mark_white", "#F7F7F2", 0.3f);
        public static Material MarkYellow => Solid("mark_yellow", "#F5C518", 0.3f);
        public static Material MarkPink => Solid("mark_pink", "#F0759B", 0.3f);

        // ---------- buildings ----------
        static readonly (string name, string hex)[] s_Facades =
        {
            ("cream", "#F3E3C3"), ("peach", "#F6B48C"), ("pink", "#F29CB2"), ("mint", "#9ED9B8"),
            ("sky", "#9CCBEF"), ("lilac", "#C3A8E6"), ("sand", "#E9CF8F"), ("terracotta", "#D9826A")
        };

        public static int FacadeCount => s_Facades.Length;

        public static Material Facade(int index)
        {
            var (name, hex) = s_Facades[Mod(index, s_Facades.Length)];
            return Get("facade_" + name, () =>
                KMMaterials.Textured("facade_" + name, KMTextures.Facade(name, KMUtil.Hex(hex)), 3f, 0.15f));
        }

        public static Material FacadePlain(int index)
        {
            var (name, hex) = s_Facades[Mod(index, s_Facades.Length)];
            return Solid("wall_" + name, hex, 0.15f);
        }

        static readonly string[] s_Awnings = { "#E8484F", "#1E8C4E", "#2F7FD8", "#F2B705", "#F7F7F2", "#F08C2E" };

        public static int AwningCount => s_Awnings.Length;
        public static Material Awning(int index) => Solid("awning_" + Mod(index, s_Awnings.Length), s_Awnings[Mod(index, s_Awnings.Length)], 0.2f);

        public static Material Trim => Solid("trim_white", "#F4F1EA", 0.3f);
        public static Material Glass => Get("glass", () => KMMaterials.Glass("glass", KMUtil.Hex("#BFE6F2"), 0.32f));
        public static Material ShopWindow => Solid("shop_window", "#1F3A4D", 0.85f);
        public static Material Door => Solid("door_wood", "#7B5236", 0.3f);
        public static Material Dark => Solid("dark", "#2B2F33", 0.3f);
        public static Material Metal => Solid("metal", "#8A9199", 0.5f, 0.6f);
        public static Material WaterTank => Solid("water_tank", "#3C7DD9", 0.5f);
        public static Material Concrete => Solid("concrete", "#B9B6AE", 0.1f);

        // ---------- street furniture and nature ----------
        public static Material LampPole => Solid("lamp_purple", "#6741D9", 0.4f, 0.3f);
        public static Material LampGlow => Get("lamp_glow", () => KMMaterials.Emissive("lamp_glow", KMUtil.Hex("#FFF1C9"), 2.5f));
        public static Material Wood => Solid("wood", "#9C6B3F", 0.2f);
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
        public static Material StoreFloor => Get("store_floor", () => KMMaterials.Textured("store_floor", KMTextures.StoreFloor(), 1.2f, 0.55f));
        public static Material StoreWallInside => Solid("store_wall_inside", "#F6F1E4", 0.2f);
        public static Material StoreGreen => Solid("store_green", "#1E8C4E", 0.3f);
        public static Material StoreWhite => Solid("store_white", "#FAFAF7", 0.3f);
        public static Material SignYellow => Solid("sign_yellow", "#F2B705", 0.35f);
        public static Material Ceiling => Solid("ceiling", "#FAFAF7", 0.1f);
        public static Material LightPanel => Get("light_panel", () => KMMaterials.Emissive("light_panel", KMUtil.Hex("#FFFDF5"), 1.6f));
        public static Material ShelfMetal => Solid("shelf_metal", "#E9ECEF", 0.45f, 0.2f);
        public static Material PriceStrip => Solid("price_strip", "#FFD43B", 0.3f);
        public static Material CounterTop => Solid("counter_top", "#D9D4C7", 0.5f);
        public static Material RegisterBody => Solid("register_body", "#2E3338", 0.4f);
        public static Material RegisterScreen => Get("register_screen", () => KMMaterials.Emissive("register_screen", KMUtil.Hex("#7FD1F5"), 1.2f));
        public static Material Pallet => Solid("pallet_wood", "#B08355", 0.15f);
        public static Material TrashBin => Solid("trash_bin", "#2F9E44", 0.3f);
        public static Material FridgeBody => Solid("fridge_body", "#EEF1F4", 0.55f, 0.15f);
        public static Material FridgeInside => Solid("fridge_inside", "#DCE3EA", 0.4f, 0.1f);
        public static Material FridgeTrim => Solid("fridge_trim", "#1C6FB8", 0.4f);
        public static Material FridgeGlow => Get("fridge_glow", () => KMMaterials.Emissive("fridge_glow", KMUtil.Hex("#E8F4FF"), 2.2f));
        public static Material FridgeGlass => Get("fridge_glass", () => KMMaterials.Glass("fridge_glass", KMUtil.Hex("#DDF0FA"), 0.14f));
        public static Material Rubber => Solid("rubber", "#1F2326", 0.2f);
        public static Material DeskWood => Solid("desk_wood", "#8A6A4A", 0.3f);
        public static Material SignOpen => Solid("sign_open", "#2B8A3E", 0.4f);
        public static Material SignClosed => Solid("sign_closed", "#C92A2A", 0.4f);
        public static Material DropZone => Solid("drop_zone", "#F2B705", 0.3f);

        // ---------- products and boxes ----------
        public static Material Cardboard => Solid("cardboard", "#C89B66", 0.1f);
        public static Material CardboardInside => Solid("cardboard_inside", "#B08452", 0.1f);
        public static Material Tape => Solid("box_tape", "#A97C4D", 0.4f);
        public static Material BottlePlastic => Get("bottle_plastic", () => KMMaterials.Glass("bottle_plastic", KMUtil.Hex("#B9E3F5"), 0.6f));
        public static Material CapWhite => Solid("cap_white", "#F8F9FA", 0.5f);
        public static Material CanSilver => Solid("can_silver", "#C9CED4", 0.7f, 0.8f);
        public static Material Label(string name, Color color) => Get("label_" + name, () => KMMaterials.Solid("label_" + name, color, 0.35f));

        static int Mod(int value, int count) => ((value % count) + count) % count;
    }
}
