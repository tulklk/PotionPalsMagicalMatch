using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Magic Shop sprites (Assets/_PotionPals/Art/UI/Shop/…), same anti-aliased SDF pipeline and palette as Settings / Daily Rewards:
    /// background, header, frames, tabs, cards (9-sliced), buy buttons, badge ribbons, icons and seven coin artworks that grow
    /// from a small stack to a legendary chest. No text, names, amounts or prices are baked into any sprite.
    /// </summary>
    public static partial class PotionPalsSettingsArt
    {
        public const string ShopRoot = PotionPalsPaths.Root + "/Art/UI/Shop";
        static string SH(string name) => ShopRoot + "/" + name + ".png";

        public static readonly string ShopBG = SH("BG_MagicShop"), ShopHeader = SH("Shop_Header"), ShopResourceFrame = SH("Shop_Resource_Frame"),
            ShopTabSelected = SH("Shop_Tab_Selected"), ShopTabNormal = SH("Shop_Tab_Normal"), ShopBundleCard = SH("Shop_Bundle_Card"),
            ShopRewardPanel = SH("Shop_Bundle_Reward_Panel"), ShopCoinCard = SH("Shop_Coin_Card"), ShopBoosterCard = SH("Shop_Booster_Card"),
            ShopOfferCard = SH("Shop_Offer_Card"), ShopBuy = SH("Shop_Purchase_Button"), ShopBuyDisabled = SH("Shop_Purchase_Button_Disabled"),
            BadgePopular = SH("Shop_Badge_Popular"), BadgeBest = SH("Shop_Badge_BestValue"), BadgeStarter = SH("Shop_Badge_Starter"),
            IconShop = SH("Icon_Shop"), IconBack = SH("Icon_Back"), IconRemoveAds = SH("Icon_RemoveAds"), IconPlus = SH("Icon_Plus"), IconRestore = SH("Icon_Restore"),
            CoinStack = SH("Coin_Stack_Small"), CoinPile = SH("Coin_Pile_Medium"), CoinPouch = SH("Coin_Pouch"), CoinBag = SH("Coin_Bag"),
            CoinCauldron = SH("Coin_Cauldron"), CoinChest = SH("Coin_Chest"), CoinLegendary = SH("Coin_Legendary_Chest"), BoosterBundleArt = SH("Shop_Booster_Bundle"),
            ShopBgPattern = SH("BG_MagicShop_Pattern");

        public static string[] ShopAll => new[]
        {
            ShopBG, ShopHeader, ShopResourceFrame, ShopTabSelected, ShopTabNormal, ShopBundleCard, ShopRewardPanel, ShopCoinCard, ShopBoosterCard, ShopOfferCard,
            ShopBuy, ShopBuyDisabled, BadgePopular, BadgeBest, BadgeStarter, IconShop, IconBack, IconRemoveAds, IconPlus, IconRestore,
            CoinStack, CoinPile, CoinPouch, CoinBag, CoinCauldron, CoinChest, CoinLegendary, BoosterBundleArt, ShopBgPattern,
        };

        [MenuItem("Tools/Potion Pals/Shop/Generate Magic Shop Art", priority = 160)]
        public static void GenerateShopMenu() => Debug.Log("[PotionPals] " + string.Join("\n", GenerateShop()));

        static readonly Color Emerald = H("#2FBF74"), EmeraldTop = H("#7BEBA8"), EmeraldDark = H("#1C8A52"), EmeraldLip = H("#14683D");

        public static List<string> GenerateShop()
        {
            var log = new List<string>();
            Write(ShopBG, Background(512, 1024), 0, log);
            Write(ShopHeader, ShopHeaderArt(512, 200), 0, log, new Vector4(120, 60, 120, 60));
            Write(ShopResourceFrame, Frame(256, 112, H("#24143D"), H("#3A2463"), H("#C9A0F0"), H("#6E4BA6"), 44), 0, log, new Vector4(56, 40, 56, 40));
            Write(ShopTabSelected, Pill(256, 120, Gold, GoldLight, GoldDark, GoldEdge, H("#B8711F")), 0, log, new Vector4(64, 40, 64, 40));
            Write(ShopTabNormal, Pill(256, 120, H("#3E2366"), H("#5A3790"), H("#2C1850"), H("#8C66C8"), H("#1E1036")), 0, log, new Vector4(64, 40, 64, 40));
            Write(ShopBundleCard, Card(256, 256, H("#FFF3DC"), H("#F3DDB4"), GoldLight, GoldEdge), 0, log, new Vector4(70, 70, 70, 70));
            Write(ShopRewardPanel, Frame(256, 160, H("#E7CC9E"), H("#F1DDB7"), H("#FFF6E4"), H("#C79B5E"), 40), 0, log, new Vector4(52, 52, 52, 52));
            Write(ShopCoinCard, Card(256, 256, H("#FFF0D6"), H("#F0D7AE"), GoldLight, GoldEdge), 0, log, new Vector4(70, 70, 70, 70));
            Write(ShopBoosterCard, Card(256, 256, H("#F4E9FF"), H("#E2CFF7"), H("#E9C46A"), H("#7A4A9E"), true), 0, log, new Vector4(70, 70, 70, 70));
            Write(ShopOfferCard, Card(256, 256, H("#7E47BE"), H("#5A2C94"), GoldLight, GoldEdge), 0, log, new Vector4(70, 70, 70, 70));
            Write(ShopBuy, Pill(384, 160, Emerald, EmeraldTop, EmeraldDark, H("#0F4F2E"), EmeraldLip), 0, log, new Vector4(80, 50, 80, 60));
            Write(ShopBuyDisabled, Pill(384, 160, H("#8D8698"), H("#B1AABD"), H("#6E687D"), H("#4E495B"), H("#45404F")), 0, log, new Vector4(80, 50, 80, 60));
            Write(BadgePopular, Ribbon(320, 96, Ruby, H("#F07A8E"), RubyDark), 0, log, new Vector4(60, 30, 60, 30));
            Write(BadgeBest, Ribbon(320, 96, Gold, GoldLight, GoldDark), 0, log, new Vector4(60, 30, 60, 30));
            Write(BadgeStarter, Ribbon(320, 96, Mint, H("#9AF2C8"), MintDark), 0, log, new Vector4(60, 30, 60, 30));
            Write(IconShop, ShopIcon(256), 0, log);
            Write(IconBack, RoundIcon(256, (x, y) => Mathf.Min(Capsule(x, y, 150, 70, 96, 128, 17), Capsule(x, y, 96, 128, 150, 186, 17))), 0, log);
            // Remove Ads / Restore Purchases: hand-tuned art drawn by Tools/ShopArt/draw_offer_icons.ps1 (booster-style badges).
            // Only generated here as a fallback when the files are missing, never overwritten.
            if (!File.Exists(IconRestore))
                Write(IconRestore, RoundIcon(256, (x, y) => Mathf.Min(Arc(x, y, 128, 128, 200f, 2.3f, 62, 14),
                                                                       Poly(x, y, new[] { V(46, 150), V(100, 150), V(72, 104) }) - 6f)), 0, log);
            if (!File.Exists(IconRemoveAds)) Write(IconRemoveAds, RemoveAdsArt(256), 0, log);
            Write(IconPlus, PlusArt(128), 0, log);
            Write(CoinStack, CoinArtwork(0), 0, log);
            Write(CoinPile, CoinArtwork(1), 0, log);
            Write(CoinPouch, PouchArt(256, H("#7C3BBE"), H("#B47CE4"), 0), 0, log);
            Write(CoinBag, PouchArt(256, H("#8A5A2B"), H("#C68A4E"), 1), 0, log);
            Write(CoinCauldron, CauldronArt(256), 0, log);
            Write(CoinChest, ChestArt(256, false), 0, log);
            Write(CoinLegendary, ChestArt(256, true), 0, log);
            Write(BoosterBundleArt, BoosterBundleFromIcons(320), 0, log); // the real Undo / Shuffle / Magic Match icons, overlapped
            Write(ShopBgPattern, MagicCirclePattern(512), 0, log);
            AssetDatabase.SaveAssets();
            log.Add("Magic Shop art: " + ShopAll.Length + " sprites in " + ShopRoot);
            return log;
        }

        // ==================================================================== frames / cards
        static Canvas Background(int w, int h)
        {
            var c = new Canvas(w, h);
            c.Fill((x, y) => -1f, (x, y) =>
            {
                float t = y / h, dx = (x - w * 0.5f) / w, dy = (y - h * 0.72f) / h;
                var col = Color.Lerp(H("#140A24"), H("#3B2166"), Mathf.SmoothStep(0f, 1f, t));
                float glow = Mathf.Exp(-(dx * dx * 6f + dy * dy * 9f));
                return Color.Lerp(col, H("#7A49B8"), glow * 0.55f);
            });
            var rng = new System.Random(5);
            for (int i = 0; i < 70; i++)
            {
                float sx = (float)rng.NextDouble() * w, sy = (float)rng.NextDouble() * h, sr = 0.8f + (float)rng.NextDouble() * 2.2f;
                c.Fill((x, y) => Circle(x, y, sx, sy, sr), A(Color.Lerp(Cream, GoldLight, (float)rng.NextDouble()), 0.35f + (float)rng.NextDouble() * 0.5f), 1.5f);
            }
            return c;
        }

        static Canvas ShopHeaderArt(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f + 8, w / 2f - 6, h / 2f - 14, 40);
            c.Fill(Shift(box, 0, -8), A(Ink, 0.5f), 6f);
            c.Fill(box, GoldEdge);
            c.Fill(Grow(box, -3), VGrad(GoldDark, GoldLight, 0, h));
            c.Fill(Grow(box, -11), VGrad(H("#4A2381"), H("#8B52CC"), 10, h - 10));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, w / 2f, h - 50, w / 2f - 50, 14, 14), Grow(box, -14)(x, y)), A(Color.white, 0.16f), 3f);
            return c;
        }

        static Canvas Frame(int w, int h, Color face, Color faceTop, Color rim, Color rimDark, float r)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 4, h / 2f - 4, r);
            c.Fill(box, rimDark);
            c.Fill(Grow(box, -2.5f), A(rim, 0.9f));
            c.Fill(Grow(box, -5f), VGrad(face, faceTop, 0, h));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, w / 2f, 14, w / 2f - 20, 6, 6), Grow(box, -6)(x, y)), A(Ink, 0.18f), 4f); // inner bottom shade
            return c;
        }

        static Canvas Card(int w, int h, Color face, Color faceBottom, Color rim, Color rimDark, bool softRim = false)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f + 6, w / 2f - 14, h / 2f - 20, 46);
            c.Fill(Shift(box, 0, -10), A(Ink, 0.4f), 8f);                                    // soft drop shadow
            c.Fill(box, rimDark);
            c.Fill(Grow(box, -3), VGrad(rimDark, rim, 0, h));
            c.Fill(Grow(box, softRim ? -6f : -9f), VGrad(faceBottom, face, 20, h - 20));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, w / 2f, h - 46, w / 2f - 46, 12, 12), Grow(box, -12)(x, y)), A(Color.white, 0.25f), 3f);
            return c;
        }

        static Canvas Ribbon(int w, int h, Color face, Color faceTop, Color dark)
        {
            var c = new Canvas(w, h);
            Sdf body = (x, y) => RBox(x, y, w / 2f, h / 2f + 4, w / 2f - 30, h / 2f - 16, 20);
            Sdf tailL = (x, y) => Poly(x, y, new[] { V(6, h / 2f - 18), V(48, h / 2f - 18), V(48, h / 2f + 22), V(6, h / 2f + 22), V(22, h / 2f + 2) });
            Sdf tailR = (x, y) => Poly(x, y, new[] { V(w - 6, h / 2f - 18), V(w - 6, h / 2f + 22), V(w - 48, h / 2f + 22), V(w - 48, h / 2f - 18), V(w - 22, h / 2f + 2) });
            c.Fill(Shift(Union(body, tailL, tailR), 0, -5), A(Ink, 0.4f), 3f);
            c.Fill(Union(tailL, tailR), dark);
            c.Fill(body, A(dark, 1f));
            c.Fill(Grow(body, -3), VGrad(face, faceTop, h / 2f - 30, h / 2f + 36));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, w / 2f, h / 2f + 20, w / 2f - 50, 6, 6), Grow(body, -5)(x, y)), A(Color.white, 0.3f), 2f);
            return c;
        }

        // ==================================================================== icons
        static Canvas RoundIcon(int s, Sdf glyph)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 4, r = 112f;
            c.Fill((x, y) => Circle(x, y, cx, cy - 10, r), A(Ink, 0.45f), 4f);
            c.Fill((x, y) => Circle(x, y, cx, cy - 8, r), H("#3E1F6A"));
            c.Fill((x, y) => Circle(x, y, cx, cy, r), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 3), VGrad(GoldDark, GoldLight, cy - r, cy + r));
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 14), VGrad(H("#6B34A8"), H("#9A5BD6"), cy - r, cy + r));
            c.Fill(Shift(glyph, 0, -5), A(Ink, 0.5f), 3f);
            c.Fill(glyph, VGrad(CreamShade, Cream, 50, 210));
            return c;
        }

        static Canvas ShopIcon(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f;
            // tote bag: wider at the bottom, two small handles (a single big arc read as a padlock)
            Sdf bag = (x, y) => Poly(x, y, new[] { V(cx - 70, 168), V(cx + 70, 168), V(cx + 92, 30), V(cx - 92, 30) }) - 16f;
            Sdf handle = Union((x, y) => Mathf.Max(Mathf.Abs(Circle(x, y, cx - 36, 176, 24)) - 7f, -(y - 176)),
                               (x, y) => Mathf.Max(Mathf.Abs(Circle(x, y, cx + 36, 176, 24)) - 7f, -(y - 176)));
            c.Fill(Shift(Union(bag, handle), 0, -7), A(Ink, 0.45f), 4f);
            c.Fill(handle, GoldEdge); c.Fill(Grow(handle, -3), VGrad(GoldDark, GoldLight, 150, 225));
            c.Fill(bag, GoldEdge);
            c.Fill(Grow(bag, -5), VGrad(H("#6A2FA6"), H("#B67AEA"), 26, 174));
            var star = StarPts(cx, 98, 40, 18);
            c.Fill((x, y) => Poly(x, y, star) - 4f, GoldEdge);
            c.Fill((x, y) => Poly(x, y, star) - 1f, VGrad(H("#E9A53A"), H("#FFF1B8"), 60, 140));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, cx - 44, 140, 16, 26, 10), Grow(bag, -10)(x, y)), A(Color.white, 0.25f), 2f);
            return c;
        }

        static Canvas RemoveAdsArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f;
            Sdf screen = (x, y) => RBox(x, y, cx, cy + 6, 70, 52, 14);
            c.Fill(screen, H("#2A1446"));
            c.Fill(Grow(screen, -6), VGrad(H("#5A3A8A"), H("#8C66C8"), cy - 46, cy + 58));
            c.Fill((x, y) => Poly(x, y, new[] { V(cx - 16, cy + 30), V(cx - 16, cy - 18), V(cx + 24, cy + 6) }) - 3f, Cream);        // play glyph
            c.Fill((x, y) => Capsule(x, y, cx - 26, cy - 62, cx + 26, cy - 62, 8), H("#2A1446"));
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 104)) - 12f, Ruby);
            c.Fill((x, y) => Capsule(x, y, cx - 72, cy + 72, cx + 72, cy - 72, 12), Ruby);
            return c;
        }

        static Canvas PlusArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 2, r = 54;
            c.Fill((x, y) => Circle(x, y, cx, cy - 5, r), A(Ink, 0.45f), 3f);
            c.Fill((x, y) => Circle(x, y, cx, cy, r), Cream);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 6), VGrad(EmeraldDark, EmeraldTop, cy - r, cy + r));
            Sdf plus = Union((x, y) => Capsule(x, y, cx - 24, cy, cx + 24, cy, 9), (x, y) => Capsule(x, y, cx, cy - 24, cx, cy + 24, 9));
            c.Fill(Shift(plus, 0, -3), A(EmeraldLip, 0.7f), 2f);
            c.Fill(plus, Color.white);
            return c;
        }

        // ==================================================================== coin artworks (grow pack by pack)
        static void FlatCoin(Canvas c, float cx, float cy, float rx, float ry)
        {
            c.Fill((x, y) => Ellipse(x, y, cx, cy - ry * 0.55f, rx, ry, 0f), H("#A9661C"));                 // thickness
            c.Fill((x, y) => Ellipse(x, y, cx, cy, rx, ry, 0f), GoldEdge);
            c.Fill((x, y) => Ellipse(x, y, cx, cy, rx - 4, ry - 3, 0f), VGrad(H("#E39A2E"), H("#FFE38A"), cy - ry, cy + ry));
            c.Fill((x, y) => Mathf.Abs(Ellipse(x, y, cx, cy, rx * 0.68f, ry * 0.62f, 0f)) - 2.5f, A(H("#B8711F"), 0.8f));
        }

        static void FrontCoin(Canvas c, float cx, float cy, float r)
        {
            c.Fill((x, y) => Circle(x, y, cx + r * 0.08f, cy - r * 0.06f, r), H("#A9661C"));
            c.Fill((x, y) => Circle(x, y, cx, cy, r), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 4), VGrad(H("#E39A2E"), H("#FFE38A"), cy - r, cy + r));
            var star = StarPts(cx, cy - 1, r * 0.5f, r * 0.22f);
            c.Fill((x, y) => Poly(x, y, star) - 2f, VGrad(H("#F3B84A"), H("#FFF4C2"), cy - r * 0.5f, cy + r * 0.5f));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx - r * 0.3f, cy + r * 0.4f, r * 0.5f), Circle(x, y, cx, cy, r - 6)), A(Color.white, 0.25f), 2f);
        }

        static Canvas CoinArtwork(int size)
        {
            var c = new Canvas(256, 256);
            c.Fill((x, y) => Ellipse(x, y, 128, 52, 100, 22, 0f), A(Ink, 0.35f), 8f);
            if (size == 0)
            {
                for (int i = 0; i < 4; i++) FlatCoin(c, 108, 66 + i * 20, 62, 22);
                FrontCoin(c, 176, 96, 46);
            }
            else
            {
                float[][] heap = { new[] { 60f, 70f }, new[] { 128f, 66f }, new[] { 196f, 70f }, new[] { 94f, 96f }, new[] { 162f, 96f }, new[] { 128f, 124f } };
                foreach (var h in heap) FlatCoin(c, h[0], h[1], 52, 19);
                FrontCoin(c, 84, 150, 40); FrontCoin(c, 168, 156, 44); FrontCoin(c, 126, 186, 46);
            }
            return c;
        }

        static Canvas PouchArt(int s, Color bag, Color bagTop, int variant)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f;
            c.Fill((x, y) => Ellipse(x, y, cx, 34, 96, 20, 0f), A(Ink, 0.35f), 8f);
            if (variant == 1) { FrontCoin(c, 52, 58, 30); FrontCoin(c, 208, 54, 28); }
            Sdf body = (x, y) => Ellipse(x, y, cx, 100, 92, 78, 0f);
            Sdf neck = (x, y) => Poly(x, y, new[] { V(cx - 34, 160), V(cx + 34, 160), V(cx + 54, 204), V(cx - 54, 204) }) - 10f;
            c.Fill(Shift(Union(body, neck), 0, -5), A(Ink, 0.4f), 4f);
            c.Fill(Union(body, neck), H("#2A1446"));
            c.Fill(Grow(Union(body, neck), -5), VGrad(bag, bagTop, 20, 214));
            c.Fill((x, y) => Mathf.Max(Ellipse(x, y, cx - 40, 130, 26, 40, 20f), Grow(body, -10)(x, y)), A(Color.white, 0.22f), 3f);
            c.Fill((x, y) => RBox(x, y, cx, 164, 52, 10, 8), GoldEdge);                       // gold tie
            c.Fill((x, y) => RBox(x, y, cx, 164, 48, 6, 6), VGrad(GoldDark, GoldLight, 156, 172));
            FrontCoin(c, cx, 96, variant == 1 ? 40 : 34);                                      // emblem coin
            for (int i = 0; i < 3; i++) FrontCoin(c, cx - 26 + i * 26, 222 - (i == 1 ? 0 : 8), 20); // coins peeking out
            return c;
        }

        static Canvas CauldronArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f;
            c.Fill((x, y) => Ellipse(x, y, cx, 30, 104, 20, 0f), A(Ink, 0.35f), 8f);
            float[][] top = { new[] { 70f, 168f }, new[] { 128f, 176f }, new[] { 186f, 168f }, new[] { 100f, 190f }, new[] { 156f, 190f } };
            foreach (var t in top) FlatCoin(c, t[0], t[1], 46, 17);
            FrontCoin(c, 128, 206, 30);
            Sdf pot = (x, y) => Mathf.Max(Ellipse(x, y, cx, 104, 104, 84, 0f), y - 160f);
            c.Fill(Shift(pot, 0, -6), A(Ink, 0.4f), 4f);
            c.Fill(pot, H("#2A1446"));
            c.Fill(Grow(pot, -5), VGrad(H("#4A2381"), H("#8B52CC"), 22, 160));
            c.Fill((x, y) => Ellipse(x, y, cx, 158, 108, 18, 0f), GoldEdge);
            c.Fill((x, y) => Ellipse(x, y, cx, 158, 104, 14, 0f), VGrad(GoldDark, GoldLight, 146, 172));
            c.Fill((x, y) => Poly(x, y, new[] { V(cx, 120), V(cx + 18, 98), V(cx, 76), V(cx - 18, 98) }) - 2f, H("#E7A8FF"));
            c.Fill((x, y) => Mathf.Max(Ellipse(x, y, cx - 48, 112, 18, 30, 20f), Grow(pot, -10)(x, y)), A(Color.white, 0.22f), 3f);
            return c;
        }

        static Canvas ChestArt(int s, bool legendary)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f;
            if (legendary) c.Fill((x, y) => Circle(x, y, cx, 140, 110), A(H("#FFD978"), 0.45f), 46f);
            c.Fill((x, y) => Ellipse(x, y, cx, 34, 110, 20, 0f), A(Ink, 0.35f), 8f);
            // open lid behind the treasure
            Sdf lid = (x, y) => RBox(x, y, cx, 182, 98, 34, 26);
            c.Fill(lid, GoldEdge); c.Fill(Grow(lid, -5), VGrad(H("#5A2C94"), H("#9A5BD6"), 150, 214));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, cx, 182, 100, 6, 2), lid(x, y)), A(GoldLight, 0.9f));
            // coins (and crystals) heaped inside
            float[][] heap = { new[] { 70f, 132f }, new[] { 128f, 140f }, new[] { 186f, 132f }, new[] { 98f, 154f }, new[] { 158f, 154f } };
            foreach (var h in heap) FlatCoin(c, h[0], h[1], 44, 16);
            if (legendary)
            {
                foreach (var (px, ph, col) in new[] { (84f, 70f, H("#B47CE4")), (172f, 80f, H("#7FD8FF")), (128f, 96f, H("#F06A82")) })
                {
                    var pts = new[] { V(px, 140 + ph), V(px + 20, 140 + ph * 0.45f), V(px, 140), V(px - 20, 140 + ph * 0.45f) };
                    c.Fill((x, y) => Poly(x, y, pts) - 2f, H("#2A1446"));
                    c.Fill((x, y) => Poly(x, y, pts) + 2f, VGrad(col, Color.white, 140, 140 + ph));
                }
            }
            FrontCoin(c, 104, 168, 26); FrontCoin(c, 160, 172, 28);
            // chest body
            Sdf body = (x, y) => RBox(x, y, cx, 86, 104, 56, 18);
            c.Fill(Shift(body, 0, -6), A(Ink, 0.4f), 4f);
            c.Fill(body, GoldEdge);
            c.Fill(Grow(body, -5), VGrad(H("#4A2381"), H("#8B52CC"), 34, 140));
            foreach (float bx in new[] { cx - 62, cx + 62 }) c.Fill((x, y) => Mathf.Max(RBox(x, y, bx, 86, 10, 56, 2), body(x, y)), VGrad(GoldDark, GoldLight, 30, 142));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, cx, 126, 104, 8, 2), body(x, y)), VGrad(GoldDark, GoldLight, 118, 134));
            Sdf lockPlate = (x, y) => RBox(x, y, cx, 96, 22, 26, 8);
            c.Fill(lockPlate, GoldEdge); c.Fill(Grow(lockPlate, -3), VGrad(GoldDark, GoldLight, 70, 122));
            c.Fill((x, y) => Poly(x, y, new[] { V(cx, 110), V(cx + 9, 98), V(cx, 84), V(cx - 9, 98) }) - 1f, legendary ? H("#F06A82") : H("#B47CE4"));
            if (legendary) foreach (var (sx, sy, sr) in new[] { (40f, 200f, 16f), (214f, 210f, 13f), (206f, 100f, 10f) })
                c.Fill((x, y) => Poly(x, y, StarPts(sx, sy, sr, sr * 0.42f)), A(Color.white, 0.95f));
            return c;
        }

        /// <summary>Reads a texture's pixels at <paramref name="size"/>² through a temporary RenderTexture (works with non-readable imports).</summary>
        static Color[] ReadIcon(string path, int size)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) return null;
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>Alpha-composites an icon (size² pixels, bottom-up) onto the canvas with its centre at (cx, cy).</summary>
        static void Over(Canvas c, Color[] icon, int size, int cx, int cy)
        {
            if (icon == null) return;
            int x0 = cx - size / 2, y0 = cy - size / 2;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int dx = x0 + x, dy = y0 + y;
                    if (dx < 0 || dy < 0 || dx >= c.W || dy >= c.Hh) continue;
                    var s = icon[y * size + x];
                    if (s.a <= 0f) continue;
                    int i = dy * c.W + dx;
                    var d = c.Px[i];
                    float a = s.a + d.a * (1f - s.a);
                    if (a <= 0f) continue;
                    c.Px[i] = new Color((s.r * s.a + d.r * d.a * (1f - s.a)) / a, (s.g * s.a + d.g * d.a * (1f - s.a)) / a, (s.b * s.a + d.b * d.a * (1f - s.a)) / a, a);
                }
        }

        /// <summary>Magic Booster Bundle: the three gameplay booster icons, slightly overlapped — the player sees what they buy.</summary>
        static Canvas BoosterBundleFromIcons(int s)
        {
            var c = new Canvas(s, s);
            const int size = 196; // large enough to read inside a 156 px card slot
            c.Fill((x, y) => Circle(x, y, s / 2f, s / 2f, s * 0.42f), A(H("#D8A6FF"), 0.35f), 36f);           // soft magic halo
            var undo = ReadIcon(PotionPalsFtueBuilder.IconUndo, size);
            var shuffle = ReadIcon(PotionPalsFtueBuilder.IconShuffle, size);
            var magic = ReadIcon(PotionPalsFtueBuilder.IconMagic, size);
            Over(c, undo, size, 99, 214);
            Over(c, shuffle, size, s - 99, 214);
            c.Fill((x, y) => Circle(x, y, s / 2f, 96, 86), A(Ink, 0.35f), 8f);                                 // contact shadow of the front icon
            Over(c, magic, size, s / 2, 110);
            return c;
        }

        /// <summary>Faint magic circle (white line art) for the shop background, shown at ~6 % opacity.</summary>
        static Canvas MagicCirclePattern(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f;
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 236)) - 3f, Color.white, 1.5f);
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 214)) - 1.6f, Color.white, 1.5f);
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 128)) - 2f, Color.white, 1.5f);
            for (int k = 0; k < 2; k++)                                                               // hexagram
            {
                var tri = new Vector2[3];
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.Deg2Rad * (90f + k * 180f + i * 120f);
                    tri[i] = V(cx + Mathf.Cos(a) * 210f, cy + Mathf.Sin(a) * 210f);
                }
                c.Fill((x, y) => Mathf.Abs(Poly(x, y, tri)) - 1.8f, Color.white, 1.5f);
            }
            for (int i = 0; i < 24; i++)                                                              // rune dots on the ring
            {
                float a = Mathf.Deg2Rad * (i * 15f);
                float px = cx + Mathf.Cos(a) * 225f, py = cy + Mathf.Sin(a) * 225f;
                c.Fill((x, y) => Circle(x, y, px, py, i % 3 == 0 ? 5f : 3f), Color.white);
            }
            return c;
        }

        static Canvas BoosterBundle(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f;
            c.Fill((x, y) => Circle(x, y, cx, 128, 104), A(H("#D8A6FF"), 0.4f), 36f);
            var colors = new[] { (H("#4FB6E8"), H("#A9E6FF")), (H("#9B5DE5"), H("#D6B4FF")), (H("#E85A9B"), H("#FFB3D6")) };
            var pos = new[] { V(76, 92), V(180, 92), V(128, 160) };
            for (int i = 0; i < 3; i++)
            {
                var p = pos[i]; var (lo, hi) = colors[i];
                c.Fill((x, y) => Circle(x, y, p.x, p.y - 6, 52), A(Ink, 0.4f), 4f);
                c.Fill((x, y) => Circle(x, y, p.x, p.y, 52), GoldEdge);
                c.Fill((x, y) => Circle(x, y, p.x, p.y, 48), VGrad(lo, hi, p.y - 48, p.y + 48));
                var star = StarPts(p.x, p.y, 24, 10);
                c.Fill((x, y) => Poly(x, y, star) - 1f, A(Color.white, 0.95f));
                c.Fill((x, y) => Mathf.Max(Circle(x, y, p.x - 14, p.y + 18, 22), Circle(x, y, p.x, p.y, 44)), A(Color.white, 0.25f), 2f);
            }
            return c;
        }
    }
}
