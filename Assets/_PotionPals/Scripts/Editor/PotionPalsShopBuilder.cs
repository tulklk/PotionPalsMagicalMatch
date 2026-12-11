using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Presentation;
using PotionPals.UI;
using PotionPals.VFX;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using A = PotionPals.EditorTools.PotionPalsSettingsArt;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using S = PotionPals.EditorTools.PotionPalsSettingsBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;
using F = PotionPals.EditorTools.PotionPalsFtueBuilder;
using MS = PotionPals.EditorTools.PotionPalsShopSkin;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Magic Shop setup (idempotent, SCN_Main): art, the catalog asset (created once, designer edits kept), six reusable prefabs
    /// (purchase button, resource item, bundle / coin / booster / offer cards — editable in Prefabs/Shop), the full-screen shop
    /// (fixed header, resource bar, tabs, ScrollRect pages), the shop message popup and the entry points (Home shop button,
    /// coin "+" on the Home HUD, gameplay HUD button). Running it again replaces only these objects.
    /// </summary>
    public static class PotionPalsShopBuilder
    {
        public const string CatalogPath = PotionPalsPaths.Root + "/Data/Shop/SC_MagicShop.asset";
        public const string PrefabDir = PotionPalsPaths.Root + "/Prefabs/Shop";
        public static readonly string ButtonPrefab = PrefabDir + "/PF_Shop_PurchaseButton.prefab", ResourcePrefab = PrefabDir + "/PF_Shop_ResourceItem.prefab",
            BundlePrefab = PrefabDir + "/PF_Shop_BundleCard.prefab", CoinPrefab = PrefabDir + "/PF_Shop_CoinCard.prefab",
            BoosterPrefab = PrefabDir + "/PF_Shop_BoosterCard.prefab", OfferPrefab = PrefabDir + "/PF_Shop_OfferCard.prefab";
        public const string RootName = "MagicShop", ScreenName = "Screen_MagicShop", MessageName = "Popup_ShopMessage", HomeButtonName = "ShopButton", PlusName = "PlusButton",
                            ConfirmName = "Popup_ShopConfirm", SuccessName = "Popup_ShopSuccess";

        static readonly Color Cream = new Color(1f, 0.94f, 0.84f, 1f);
        static readonly Color Deep = new Color(0.2f, 0.11f, 0.29f, 1f);
        static UITheme T;

        [MenuItem("Tools/Potion Pals/Shop/Build Magic Shop", priority = 161)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static ShopCatalog LoadCatalog() => AssetDatabase.LoadAssetAtPath<ShopCatalog>(CatalogPath);

        public static List<string> BuildAll()
        {
            var log = A.GenerateShop();
            log.AddRange(MS.Configure()); // the imported Magic Shop sprite pack: Single sprites, 9-slice borders, mobile compression
            T = PotionPalsArtPipeline.CreateTheme();
            var catalog = EnsureCatalog(log);
            var prefabs = BuildPrefabs(log);

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene)
            {
                if (scene.isDirty) { log.Add("Save the open scene first."); return log; }
                scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            }
            var roots = scene.GetRootGameObjects();
            var uiRoot = roots.First(g => g.name == "UIRoot").transform as RectTransform;
            var popupLayer = uiRoot.Find("PopupLayer") as RectTransform;
            var systems = roots.First(g => g.name == "Systems");
            var audio = roots.First(g => g.name == "AudioRoot").GetComponent<AudioManager>();
            var flow = systems.GetComponent<GameFlowController>();
            var feedback = systems.GetComponent<GameFeedbackController>();
            var pool = new SerializedObject(feedback).FindProperty("pool").objectReferenceValue as VfxPool;
            var home = uiRoot.GetComponentsInChildren<HomeScreenController>(true).First();
            var homeRt = (RectTransform)home.transform;
            var gameplay = uiRoot.Find("SafeArea/Screen_Gameplay") as RectTransform;
            var daily = popupLayer.GetComponentsInChildren<DailyRewardPanel>(true).FirstOrDefault();

            // ------------------------------------------------------------------ shop + message (above Settings, below Daily Rewards)
            S.Kill(popupLayer, RootName); S.Kill(popupLayer, MessageName); S.Kill(popupLayer, ConfirmName); S.Kill(popupLayer, SuccessName);
            var root = BuildShop(popupLayer, out var shop, prefabs);
            var message = BuildMessage(popupLayer);
            int at = daily != null ? daily.transform.GetSiblingIndex() : popupLayer.childCount;
            root.SetSiblingIndex(Mathf.Min(at, popupLayer.childCount - 1));
            message.transform.SetSiblingIndex(root.GetSiblingIndex() + 1);
            var confirm = BuildConfirm(popupLayer);
            confirm.transform.SetSiblingIndex(message.transform.GetSiblingIndex() + 1);
            var success = BuildSuccess(popupLayer, pool, audio);
            success.transform.SetSiblingIndex(confirm.transform.GetSiblingIndex() + 1);
            B.SetRef(shop, "confirm", confirm);
            B.SetRef(shop, "success", success);
            B.SetRef(shop, "catalog", catalog);
            B.SetRef(shop, "flow", flow);
            B.SetRef(shop, "boosterBar", uiRoot.GetComponentsInChildren<BoosterBarController>(true).FirstOrDefault());
            B.SetRef(shop, "dailyPanel", daily);
            B.SetRef(shop, "dailyConfig", PotionPalsDailyRewardBuilder.LoadConfig());
            B.SetRef(shop, "audioManager", audio);
            B.SetRef(shop, "pool", pool);
            B.SetRef(shop, "purchaseFx", AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath("VFX_TileUnlock"))?.GetComponent<VfxEffect>());
            B.SetRef(shop, "message", message);
            B.SetRef(shop, "coinIcon", B.Sp(MS.Coin)); B.SetRef(shop, "lockIcon", B.Sp(MS.Lock)); B.SetRef(shop, "shopIcon", B.Sp(MS.ShopIcon));
            B.SetRef(shop, "undoIcon", B.Sp(F.IconUndo)); B.SetRef(shop, "shuffleIcon", B.Sp(F.IconShuffle)); B.SetRef(shop, "magicIcon", B.Sp(F.IconMagic));

            // ------------------------------------------------------------------ entry points
            S.Kill(homeRt, HomeButtonName);
            HomeShopButton(homeRt, shop);
            var settingsBtn = homeRt.Find("SettingsButton") as RectTransform; // Settings: small, right next to the profile avatar (top-left)
            if (settingsBtn != null) { settingsBtn.anchorMin = settingsBtn.anchorMax = new Vector2(0f, 1f); settingsBtn.anchoredPosition = new Vector2(256, -100); settingsBtn.sizeDelta = new Vector2(104, 104); }
            var hud = homeRt.Find(PotionPalsDailyRewardBuilder.HudName);
            if (hud != null)
            {
                S.Kill(hud, PlusName);
                // the header Shop button now sits right next to the coin bar: no separate "+" on Home
                if (hud.GetComponent<GraphicRaycaster>() == null) hud.gameObject.AddComponent<GraphicRaycaster>(); // nested canvas: its "+" must be tappable
            }
            if (gameplay != null) { S.Kill(gameplay, HomeButtonName); GameplayShopButton(gameplay, shop); LayoutGameplayHeader(gameplay); }

            // Daily auto-open must also wait while the shop or its message is open
            var dailyButton = homeRt.GetComponentInChildren<DailyRewardHomeButton>(true);
            if (dailyButton != null)
                SetArray(dailyButton, "modals", popupLayer.GetComponentsInChildren<UIPopup>(true).Where(p => p.name != PotionPalsDailyRewardBuilder.PanelName).Cast<Object>().ToArray());

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AddRange(PotionPalsTypography.BuildAll());
            log.Add($"Magic Shop built: {catalog.products.Count} products, 6 prefabs in {PrefabDir}, entry points on Home / coin HUD / gameplay HUD");
            return log;
        }

        // ==================================================================== catalog
        static ShopCatalog EnsureCatalog(List<string> log)
        {
            var c = LoadCatalog();
            bool created = c == null;
            if (created)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(CatalogPath)));
                c = ScriptableObject.CreateInstance<ShopCatalog>();
                c.ApplyDefaults();
                AssetDatabase.CreateAsset(c, CatalogPath);
                log.Add("Created " + CatalogPath + " (4 offers, 4 bundles, 6 coin packs, 4 booster packs)");
            }
            // package art by tier (Magic Shop sprite pack); boosters keep the gameplay icons so they are recognised at once
            var art = new Dictionary<string, (string path, float scale)>
            {
                ["offer_starter"] = (MS.GiftPremium, 1f), ["offer_daily_gift"] = (MS.GiftBox, 0.95f), ["offer_remove_ads"] = (A.IconRemoveAds, 0.9f), ["offer_restore"] = (A.IconRestore, 0.85f),
                ["bundle_apprentice"] = (MS.CoinPouch, 0.9f), ["bundle_alchemist"] = (MS.CoinBag, 0.95f), ["bundle_grand_wizard"] = (MS.ChestGold, 1.02f), ["bundle_legendary"] = (MS.ChestLegendary, 0.82f) /* clear of the BEST VALUE tag */,
                ["coin_small"] = (MS.Coin, 0.62f), ["coin_medium"] = (MS.CoinPouch, 0.74f), ["coin_large"] = (MS.CoinBag, 0.84f), ["coin_extra_large"] = (MS.CoinTreasure, 0.92f),
                ["coin_mega"] = (MS.ChestGold, 1f), ["coin_legendary"] = (MS.ChestLegendary, 1.08f),
                ["booster_undo"] = (F.IconUndo, 1f), ["booster_shuffle"] = (F.IconShuffle, 1f), ["booster_magic"] = (F.IconMagic, 1f), ["booster_bundle"] = (A.BoosterBundleArt, 1f),
            };
            foreach (var p in c.products)
            {
                if (p == null || !art.TryGetValue(p.productId, out var a)) continue;
                // replace only empty art or the builder's own earlier placeholders (a designer's own choice is kept)
                var current = p.artwork != null ? AssetDatabase.GetAssetPath(p.artwork) : null;
                bool ours = current == null || current.StartsWith(A.ShopRoot) || current.StartsWith(A.DailyRoot);
                if (ours && current != a.path) { p.artwork = B.Sp(a.path); p.artworkScale = a.scale; }
                if (p.artworkScale <= 0f) p.artworkScale = a.scale;
            }
            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return c;
        }

        // ==================================================================== prefabs
        sealed class Prefabs { public GameObject Button, Resource; public ShopProductCardView Bundle, Coin, Booster, Offer; }

        static Prefabs BuildPrefabs(List<string> log)
        {
            Directory.CreateDirectory(Path.GetFullPath(PrefabDir));
            var r = new Prefabs();
            r.Button = Save(PurchaseButton(), ButtonPrefab);
            r.Resource = Save(ResourceItem(), ResourcePrefab);
            r.Bundle = Save(BundleCard(r.Button), BundlePrefab).GetComponent<ShopProductCardView>();
            r.Coin = Save(CoinCard(r.Button), CoinPrefab).GetComponent<ShopProductCardView>();
            r.Booster = Save(BoosterCard(r.Button), BoosterPrefab).GetComponent<ShopProductCardView>();
            r.Offer = Save(OfferCard(r.Button), OfferPrefab).GetComponent<ShopProductCardView>();
            log.Add("Shop prefabs saved in " + PrefabDir);
            return r;
        }

        static GameObject Save(RectTransform root, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, path);
            Object.DestroyImmediate(root.gameObject);
            return prefab;
        }

        static RectTransform NewRoot(string name, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            return rt;
        }

        static TextMeshProUGUI Txt(RectTransform parent, string name, string text, bool title, float size, Color color, Vector2 anchor, Vector2 pos, Vector2 box,
                                   TextAlignmentOptions align = TextAlignmentOptions.Center, bool wrap = false)
        {
            var t = B.Text(B.Child(name, parent), text, title ? T.titleFont : T.bodyFont, null, size, color, FontStyles.Normal, align);
            B.Place(t.rectTransform, anchor, pos, box);
            if (wrap) t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static Image Pic(RectTransform parent, string name, string sprite, Vector2 pos, Vector2 size, bool preserve = true)
        {
            var i = B.Img(B.Child(name, parent), B.Sp(sprite), Color.white, preserve: preserve);
            B.Place(i.rectTransform, new Vector2(0.5f, 0.5f), pos, size);
            return i;
        }

        static Image Sliced(RectTransform parent, string name, string sprite, float ppu = 1f)
        {
            var i = B.Img(B.Child(name, parent), B.Sp(sprite), Color.white);
            i.type = Image.Type.Sliced; i.pixelsPerUnitMultiplier = ppu;
            B.Stretch(i.rectTransform);
            return i;
        }

        static RectTransform PurchaseButton()
        {
            var root = NewRoot("PF_Shop_PurchaseButton", new Vector2(300, 110));
            var body = B.Child("Body", root); B.Stretch(body);
            var bg = Sliced(body, "Background", MS.BuyNormal, 1.6f); bg.raycastTarget = true;
            var coin = Pic(body, "CoinIcon", MS.Coin, Vector2.zero, new Vector2(58, 58));
            B.Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(50, 5), new Vector2(58, 58));
            coin.gameObject.SetActive(false);
            var label = B.Text(B.Child("SH_Price", body), "₫0", T.titleFont, null, 46, Cream, FontStyles.Normal);
            B.Stretch(label.rectTransform, 20, 14, 20, 10);
            var demo = B.Child("DemoTag", root); B.Place(demo, new Vector2(1f, 1f), new Vector2(-34, 2), new Vector2(124, 44));
            var dImg = B.Img(demo, B.Sp(MS.BadgeGold), Color.white); dImg.type = Image.Type.Sliced; dImg.pixelsPerUnitMultiplier = 2.2f;
            var dl = B.Text(B.Child("SH_Demo", demo), "DEMO", T.titleFont, null, 26, Deep, FontStyles.Normal); B.Stretch(dl.rectTransform, 12, 4, 12, 4);
            demo.gameObject.SetActive(false);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = bg; btn.transition = Selectable.Transition.SpriteSwap; // Buy_Pressed while held
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", body);
            Press(fb);
            var v = root.gameObject.AddComponent<PurchaseButtonView>();
            B.SetRef(v, "button", btn); B.SetRef(v, "body", bg); B.SetRef(v, "label", label); B.SetRef(v, "coinIcon", coin);
            B.SetRef(v, "demoTag", demo.gameObject); B.SetRef(v, "demoLabel", dl);
            B.SetRef(v, "normalSprite", B.Sp(MS.BuyNormal)); B.SetRef(v, "disabledSprite", B.Sp(MS.BuyDisabled)); B.SetRef(v, "pressedSprite", B.Sp(MS.BuyPressed));
            btn.spriteState = new SpriteState { pressedSprite = B.Sp(MS.BuyPressed), disabledSprite = B.Sp(MS.BuyDisabled) };
            return root;
        }

        static RectTransform ResourceItem()
        {
            var root = NewRoot("PF_Shop_ResourceItem", new Vector2(232, 96));
            var body = B.Child("Body", root); B.Stretch(body);
            Sliced(body, "Frame", MS.TabNormal, 1.4f);
            var icon = Pic(body, "Icon", MS.Coin, Vector2.zero, new Vector2(84, 84));
            B.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(46, 3), new Vector2(84, 84));
            var amount = B.Text(B.Child("SH_Resource", body), "0", T.titleFont, null, 42, Cream, FontStyles.Normal);
            B.Stretch(amount.rectTransform, 88, 8, 16, 6);
            var v = root.gameObject.AddComponent<ShopResourceItemView>();
            B.SetRef(v, "icon", icon); B.SetRef(v, "amount", amount); B.SetRef(v, "body", body);
            return root;
        }

        static PurchaseButtonView BuyButton(RectTransform card, GameObject prefab, Vector2 anchor, Vector2 pos)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, card);
            go.name = "PurchaseButton";
            var rt = (RectTransform)go.transform;
            B.Place(rt, anchor, pos, new Vector2(300, 110));
            return go.GetComponent<PurchaseButtonView>();
        }

        static ShopProductCardView CardBase(RectTransform root, string bg, GameObject buttonPrefab, Vector2 buyAnchor, Vector2 buyPos)
        {
            var le = root.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = root.sizeDelta.x; le.preferredHeight = root.sizeDelta.y;
            root.gameObject.AddComponent<CanvasGroup>(); // entrance fade / stagger
            Sliced(root, "Background", bg, 1.2f);
            var v = root.gameObject.AddComponent<ShopProductCardView>();
            B.SetRef(v, "buy", BuyButton(root, buttonPrefab, buyAnchor, buyPos));
            B.SetRef(v, "popularBadge", B.Sp(MS.BadgeRed)); B.SetRef(v, "bestValueBadge", B.Sp(MS.BadgeGold)); B.SetRef(v, "starterBadge", B.Sp(MS.BadgeGreen));
            return v;
        }

        static void Badge(RectTransform root, ShopProductCardView v)
        {
            var badge = B.Child("Badge", root); B.Place(badge, new Vector2(0f, 1f), new Vector2(176, -4), new Vector2(300, 78));
            var img = B.Img(badge, B.Sp(MS.BadgeRed), Color.white); img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.3f;
            var l = B.Text(B.Child("SH_Badge", badge), "POPULAR", T.titleFont, null, 32, Cream, FontStyles.Normal); B.Stretch(l.rectTransform, 44, 8, 44, 10);
            badge.gameObject.SetActive(false);
            B.SetRef(v, "badge", badge.gameObject); B.SetRef(v, "badgeImage", img); B.SetRef(v, "badgeLabel", l);
        }

        static GameObject PremiumFx(RectTransform root, Vector2 at)
        {
            var fx = B.Child("PremiumFx", root); B.Stretch(fx);
            var g = B.Img(B.Child("Glow", fx), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.45f, 0.45f));
            B.Place(g.rectTransform, new Vector2(0.5f, 0.5f), at, new Vector2(320, 320));
            g.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            B.Idle(g.gameObject, UIIdleMotion.Motion.Pulse, 0.08f, 2.4f);                       // soft glow pulse
            B.Sparkle(fx, MS.SparkleSmall, at + new Vector2(-110, 90), 34, new Color(1f, 0.9f, 0.6f, 0.95f), 2.3f);
            B.Sparkle(fx, MS.SparkleSmall, at + new Vector2(105, 70), 26, new Color(1f, 0.9f, 0.6f, 0.95f), 2.9f);
            // occasional shine sweep across the card, masked to the card face, under the artwork / texts / price
            var mask = B.Child("ShineMask", fx); B.Stretch(mask, 18, 24, 18, 12);
            mask.gameObject.AddComponent<RectMask2D>();
            var shine = B.Img(B.Child("Shine", mask), B.Sp(PA.Glow), new Color(1f, 0.97f, 0.85f, 0.32f));
            shine.preserveAspect = false; shine.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            B.Place(shine.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-760, 0), new Vector2(110, 620));
            shine.rectTransform.localRotation = Quaternion.Euler(0, 0, 20f);
            var sweep = mask.gameObject.AddComponent<ShopCardShine>(); B.SetRef(sweep, "shine", shine.rectTransform);
            fx.SetAsFirstSibling(); fx.SetSiblingIndex(1); // above the card background, below the artwork
            fx.gameObject.SetActive(false);
            return fx.gameObject;
        }

        static RectTransform BundleCard(GameObject buttonPrefab)
        {
            var root = NewRoot("PF_Shop_BundleCard", new Vector2(1000, 400));
            var v = CardBase(root, MS.PanelCream, buttonPrefab, new Vector2(0.5f, 0f), new Vector2(322, 66)); // its own zone, right of the name plate
            B.SetRef(v, "premiumFx", PremiumFx(root, new Vector2(-330, 96)));
            B.SetRef(v, "artwork", Pic(root, "Artwork", MS.CoinPouch, new Vector2(-330, 88), new Vector2(216, 216))); // larger package art (scaled per tier)
            Pic(root, "CoinIcon", MS.Coin, new Vector2(-448, -34), new Vector2(58, 58));
            B.SetRef(v, "coinsLabel", Txt(root, "SH_Coins", "1,200", true, 56, Deep, new Vector2(0.5f, 0.5f), new Vector2(-288, -34), new Vector2(220, 70), TextAlignmentOptions.MidlineLeft));
            var panel = B.Img(B.Child("RewardPanel", root), B.Sp(MS.PanelLavender), Color.white); panel.type = Image.Type.Sliced;
            B.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(160, 70), new Vector2(600, 206));
            var counts = new TextMeshProUGUI[3];
            var icons = new[] { F.IconUndo, F.IconShuffle, F.IconMagic };
            for (int i = 0; i < 3; i++)
            {
                var slot = B.Child("Slot" + i, panel.rectTransform); B.Place(slot, new Vector2(0.5f, 0.5f), new Vector2(-190 + i * 190, 0), new Vector2(180, 200));
                Pic(slot, "Icon", icons[i], new Vector2(0, 26), new Vector2(110, 110));
                counts[i] = Txt(slot, "SH_Count", "×3", true, 46, Deep, new Vector2(0.5f, 0.5f), new Vector2(0, -62), new Vector2(170, 64));
            }
            var so = new SerializedObject(v); var p = so.FindProperty("boosterCounts"); p.arraySize = 3;
            for (int i = 0; i < 3; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = counts[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            var strip = B.Img(B.Child("NameStrip", root), B.Sp(MS.PanelPurple), Color.white); strip.type = Image.Type.Sliced; strip.pixelsPerUnitMultiplier = 1.2f;
            // footer: two separate zones — the name plate on the left, the price button on its own on the right (no overlap, room for long VI names)
            B.Place(strip.rectTransform, new Vector2(0f, 0f), new Vector2(340, 66), new Vector2(624, 104));
            var name = Txt(strip.rectTransform, "SH_Name", "Pack", true, 44, Cream, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, TextAlignmentOptions.MidlineLeft);
            B.Stretch(name.rectTransform, 30, 14, 22, 12);
            B.SetRef(v, "nameLabel", name);
            Badge(root, v);
            return root;
        }

        static RectTransform CoinCard(GameObject buttonPrefab)
        {
            var root = NewRoot("PF_Shop_CoinCard", new Vector2(1000, 210));
            var v = CardBase(root, MS.PanelCream, buttonPrefab, new Vector2(0.5f, 0.5f), new Vector2(310, 0));
            B.SetRef(v, "premiumFx", PremiumFx(root, new Vector2(-370, 0)));
            B.SetRef(v, "artwork", Pic(root, "Artwork", A.CoinStack, new Vector2(-380, 2), new Vector2(166, 166)));
            Pic(root, "CoinIcon", MS.Coin, new Vector2(-218, 24), new Vector2(62, 62));
            B.SetRef(v, "coinsLabel", Txt(root, "SH_Coins", "240", true, 60, Deep, new Vector2(0.5f, 0.5f), new Vector2(-30, 24), new Vector2(300, 84), TextAlignmentOptions.MidlineLeft));
            B.SetRef(v, "nameLabel", Txt(root, "SH_Desc", "Coins", false, 34, Deep, new Vector2(0.5f, 0.5f), new Vector2(-50, -44), new Vector2(390, 52), TextAlignmentOptions.MidlineLeft));
            Badge(root, v);
            return root;
        }

        static RectTransform BoosterCard(GameObject buttonPrefab)
        {
            var root = NewRoot("PF_Shop_BoosterCard", new Vector2(1000, 240));
            var v = CardBase(root, MS.PanelLavender, buttonPrefab, new Vector2(0.5f, 0.5f), new Vector2(310, 0));
            B.SetRef(v, "artwork", Pic(root, "Artwork", F.IconUndo, new Vector2(-380, 10), new Vector2(156, 156)));
            var tag = B.Img(B.Child("AmountTag", root), B.Sp(MS.BadgePurple), Color.white); tag.type = Image.Type.Sliced; tag.pixelsPerUnitMultiplier = 2.4f;
            B.Place(tag.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-326, -64), new Vector2(110, 56));
            B.SetRef(v, "amountLabel", Txt(tag.rectTransform, "SH_Amount", "×3", true, 34, Cream, new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(96, 48)));
            B.SetRef(v, "nameLabel", Txt(root, "SH_CardTitle", "Undo", true, 50, Deep, new Vector2(0.5f, 0.5f), new Vector2(-75, 58), new Vector2(400, 66), TextAlignmentOptions.MidlineLeft));
            B.SetRef(v, "descriptionLabel", Txt(root, "SH_Desc", "", false, 32, Deep, new Vector2(0.5f, 0.5f), new Vector2(-75, -24), new Vector2(400, 96), TextAlignmentOptions.TopLeft, true));
            var overlay = B.Img(B.Child("LockOverlay", root), null, new Color(0.12f, 0.06f, 0.2f, 0.55f)); B.Stretch(overlay.rectTransform, 16, 22, 16, 10);
            Pic(overlay.rectTransform, "LockIcon", MS.Lock, new Vector2(-380, 10), new Vector2(90, 90));
            B.SetRef(v, "lockLabel", Txt(overlay.rectTransform, "SH_Lock", "Unlocks at Level 3", false, 30, Cream, new Vector2(0.5f, 0.5f), new Vector2(-75, -86), new Vector2(400, 46), TextAlignmentOptions.MidlineLeft));
            overlay.gameObject.SetActive(false);
            overlay.transform.SetSiblingIndex(root.Find("PurchaseButton").GetSiblingIndex());
            B.SetRef(v, "lockOverlay", overlay.gameObject);
            return root;
        }

        static RectTransform OfferCard(GameObject buttonPrefab)
        {
            var root = NewRoot("PF_Shop_OfferCard", new Vector2(1000, 256));
            var v = CardBase(root, MS.PanelPurple, buttonPrefab, new Vector2(0.5f, 0.5f), new Vector2(310, -6));
            B.SetRef(v, "premiumFx", PremiumFx(root, new Vector2(-370, 0)));
            B.SetRef(v, "artwork", Pic(root, "Artwork", A.CoinBag, new Vector2(-370, 0), new Vector2(180, 180)));
            // text block: 24 px clear of the artwork, centred on the card's height
            B.SetRef(v, "nameLabel", Txt(root, "SH_Name", "Offer", true, 46, Cream, new Vector2(0.5f, 0.5f), new Vector2(-58, 50), new Vector2(396, 70), TextAlignmentOptions.MidlineLeft));
            B.SetRef(v, "descriptionLabel", Txt(root, "SH_OfferDesc", "", false, 32, Cream, new Vector2(0.5f, 0.5f), new Vector2(-58, -28), new Vector2(396, 92), TextAlignmentOptions.TopLeft, true));
            B.SetRef(v, "statusLabel", Txt(root, "SH_Status", "", false, 28, Cream, new Vector2(0.5f, 0.5f), new Vector2(310, 72), new Vector2(300, 40)) /* above the button: "Next reward in" → timer */);
            Badge(root, v);
            return root;
        }

        // ==================================================================== full-screen shop
        static RectTransform BuildShop(RectTransform layer, out ShopController shop, Prefabs prefabs)
        {
            var root = B.Child(RootName, layer); B.Stretch(root);
            shop = root.gameObject.AddComponent<ShopController>(); // always active: hears the gameplay "out of booster" event
            var screen = B.Child(ScreenName, root); B.Stretch(screen);
            screen.gameObject.AddComponent<CanvasGroup>();
            var bg = B.Img(B.Child("Background", screen), B.Sp(A.ShopBG), Color.white, raycast: true); B.Stretch(bg.rectTransform, -300, -500, -300, -500);
            // ambient decoration: a few soft twinkles behind everything (never over small text, never catching taps)
            var ambient = B.Child("AmbientDecoration", screen); B.Stretch(ambient);
            // a faint magic circle (≈ 6 % opacity) ties the shop to Home / Gameplay without adding noise
            var circle = B.Img(B.Child("MagicCircle", ambient), B.Sp(A.ShopBgPattern), new Color(1f, 0.92f, 0.8f, 0.05f), preserve: true);
            B.Place(circle.rectTransform, new Vector2(0.5f, 0.42f), Vector2.zero, new Vector2(1100, 1100));
            B.Idle(circle.gameObject, UIIdleMotion.Motion.Sway, 4f, 14f); // a very slow drift
            var spots = new[] { (MS.SparkleMedium, 0.06f, 0.70f, 58f, 2.6f), (MS.StarSmall, 0.95f, 0.62f, 34f, 3.1f), (MS.SparkleSmall, 0.93f, 0.33f, 44f, 2.2f),
                                (MS.StarSmall, 0.05f, 0.30f, 30f, 3.6f), (MS.SparkleSmall, 0.04f, 0.08f, 38f, 2.9f), (MS.SparkleMedium, 0.96f, 0.10f, 50f, 3.3f) };
            foreach (var (sprite, x, y, size, dur) in spots)
            {
                var s = B.Img(B.Child("Twinkle", ambient), B.Sp(sprite), new Color(1f, 1f, 1f, 0.55f), preserve: true);
                B.Place(s.rectTransform, new Vector2(x, y), Vector2.zero, Vector2.one * size);
                B.Idle(s.gameObject, UIIdleMotion.Motion.Twinkle, 0.5f, dur);
            }
            var safe = B.Child("SafeArea", screen); B.Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // ---------------- fixed header
            var header = B.Child("FixedHeader", safe);
            header.anchorMin = new Vector2(0f, 1f); header.anchorMax = new Vector2(1f, 1f); header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = new Vector2(0, -6); header.sizeDelta = new Vector2(-24, 176);
            Sliced(header, "Plaque", MS.PanelPurple, 1.2f);
            var back = B.Child("BackButton", header); B.Place(back, new Vector2(0f, 0.5f), new Vector2(96, 4), new Vector2(124, 124));
            var backImg = B.Img(back, B.Sp(MS.Back), Color.white, raycast: true, preserve: true);
            var backBtn = back.gameObject.AddComponent<Button>(); backBtn.targetGraphic = backImg; backBtn.transition = Selectable.Transition.None;
            var bfb = back.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(bfb, "body", back);
            var title = B.Text(B.Child("SH_Title", header), Loc.T("shop_title"), T.titleFont, null, 64, Cream, FontStyles.Normal);
            B.Stretch(title.rectTransform, 190, 26, 190, 22);
            SetKey(title.gameObject.AddComponent<LocalizedText>(), "shop_title");
            foreach (var x in new[] { -1f, 1f })
            {
                var s = B.Img(B.Child("Star", header), B.Sp(MS.StarSmall), Color.white, preserve: true);
                B.Place(s.rectTransform, new Vector2(0.5f + x * 0.3f, 1f), new Vector2(0, -34), new Vector2(40, 40)); // on the rim, clear of Back and the title
                B.Idle(s.gameObject, UIIdleMotion.Motion.Sway, 8f, 2.6f + (x > 0 ? 0.4f : 0f));
            }

            // ---------------- resource bar (prefab instances)
            var bar = B.Child("ResourceBar", safe); B.Place(bar, new Vector2(0.5f, 1f), new Vector2(0, -244), new Vector2(1000, 100));
            var hl = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 16; hl.childAlignment = TextAnchor.MiddleCenter; hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
            var kinds = new[] { (RewardKind.Coins, MS.Coin), (RewardKind.Undo, F.IconUndo), (RewardKind.Shuffle, F.IconShuffle), (RewardKind.MagicMatch, F.IconMagic) };
            var items = new List<Object>();
            foreach (var (kind, icon) in kinds)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.Resource, bar);
                go.name = "Resource_" + kind;
                ((RectTransform)go.transform).sizeDelta = kind == RewardKind.Coins ? new Vector2(300, 100) : new Vector2(206, 96); // the coin balance gets more room
                var item = go.GetComponent<ShopResourceItemView>();
                var so = new SerializedObject(item); so.FindProperty("kind").enumValueIndex = (int)kind; so.ApplyModifiedPropertiesWithoutUndo();
                go.transform.Find("Body/Icon").GetComponent<Image>().sprite = B.Sp(icon);
                items.Add(item);
                if (kind == RewardKind.Coins)
                {
                    // coin "+" → Coins tab (the shop is already open: it just switches tab)
                    var amountRt = go.transform.Find("Body/SH_Resource") as RectTransform;
                    amountRt.offsetMax = new Vector2(-62, amountRt.offsetMax.y);
                    var plus = B.Child(PlusName, (RectTransform)go.transform); B.Place(plus, new Vector2(1f, 0.5f), new Vector2(-30, 2), new Vector2(62, 62));
                    var pImg = B.Img(plus, B.Sp(MS.Plus), Color.white, raycast: true, preserve: true);
                    Opener(plus, shop, ShopCategory.Coins, pImg, plus);
                }
            }
            var resources = bar.gameObject.AddComponent<ShopResourceBarView>();
            SetArray(resources, "items", items.ToArray());

            // ---------------- tabs
            var tabsRt = B.Child("CategoryTabs", safe); B.Place(tabsRt, new Vector2(0.5f, 1f), new Vector2(0, -374), new Vector2(1000, 126));
            var th = tabsRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 12; th.childAlignment = TextAnchor.MiddleCenter; th.childControlWidth = th.childControlHeight = false; th.childForceExpandWidth = th.childForceExpandHeight = false;
            var tabs = new List<Object>();
            var keys = new[] { "tab_offers", "tab_bundles", "tab_coins", "tab_boosters" };
            for (int i = 0; i < 4; i++) tabs.Add(Tab(tabsRt, (ShopCategory)i, keys[i]));

            // ---------------- scroll view + one page per category
            var sv = B.Child("ScrollView", safe); B.Stretch(sv, 40, 24, 40, 452);
            var scroll = sv.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Elastic; scroll.elasticity = 0.12f;
            scroll.inertia = true; scroll.decelerationRate = 0.12f; scroll.scrollSensitivity = 40f;
            var viewport = B.Child("Viewport", sv); B.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(0, 24);
            var vpImg = B.Img(viewport, null, new Color(1f, 1f, 1f, 0f), raycast: true); // drag anywhere in the list
            scroll.viewport = viewport;
            var pages = new Object[4];
            var names = new[] { "Page_Offers", "Page_Bundles", "Page_Coins", "Page_Boosters" };
            for (int i = 0; i < 4; i++)
            {
                var page = B.Child(names[i], viewport);
                page.anchorMin = new Vector2(0f, 1f); page.anchorMax = new Vector2(1f, 1f); page.pivot = new Vector2(0.5f, 1f);
                page.anchoredPosition = Vector2.zero; page.sizeDelta = Vector2.zero;
                var vl = page.gameObject.AddComponent<VerticalLayoutGroup>();
                vl.padding = new RectOffset(0, 0, 46, 60); vl.spacing = 24; vl.childAlignment = TextAnchor.UpperCenter; // top padding: room for badges riding on the first card
                vl.childControlWidth = vl.childControlHeight = false; vl.childForceExpandWidth = vl.childForceExpandHeight = false;
                page.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                page.gameObject.AddComponent<CanvasGroup>();
                page.gameObject.SetActive(i == 1);
                pages[i] = page;
            }
            scroll.content = (RectTransform)pages[1];
            var innerPopups = B.Child("PopupLayer", safe); B.Stretch(innerPopups);   // reserved for shop-local overlays
            var anim = B.Child("AnimationLayer", safe); B.Stretch(anim);              // reserved for purchase flourishes

            // ---------------- popup lifecycle (reused): full-screen, Back = close
            var popup = screen.gameObject.AddComponent<UIPopup>();
            B.SetRef(popup, "dimmer", bg); B.SetRef(popup, "panel", safe); B.SetRef(popup, "closeButton", backBtn);
            var pso = new SerializedObject(popup); pso.FindProperty("startScale").floatValue = 0.97f; pso.ApplyModifiedPropertiesWithoutUndo();
            screen.gameObject.SetActive(false);

            B.SetRef(shop, "popup", popup);
            B.SetRef(shop, "resources", resources);
            B.SetRef(shop, "header", header);
            B.SetRef(shop, "scroll", scroll);
            SetArray(shop, "tabs", tabs.ToArray());
            SetArray(shop, "pages", pages);
            B.SetRef(shop, "bundleCard", prefabs.Bundle); B.SetRef(shop, "coinCard", prefabs.Coin);
            B.SetRef(shop, "boosterCard", prefabs.Booster); B.SetRef(shop, "offerCard", prefabs.Offer);
            return root;
        }

        static ShopTabView Tab(RectTransform parent, ShopCategory c, string key)
        {
            var root = B.Child("Tab_" + c, parent); root.sizeDelta = new Vector2(241, 120); // +15 % taller: easier to hit
            var glow = B.Img(B.Child("Glow", root), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.4f, 0.55f));
            B.Stretch(glow.rectTransform, -40, -40, -40, -40);
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            glow.gameObject.SetActive(false);
            var bg = B.Img(B.Child("Background", root), B.Sp(MS.TabNormal), Color.white, raycast: true);
            bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 1.4f; B.Stretch(bg.rectTransform);
            var tabIcon = B.Img(B.Child("Icon", root), B.Sp(c == ShopCategory.Offers ? MS.TabOffers : c == ShopCategory.Bundles ? MS.TabBundles : c == ShopCategory.Coins ? MS.TabCoins : MS.TabBoosters), Color.white, preserve: true);
            B.Place(tabIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(48, 3), new Vector2(82, 82)); // modest icon, the pill stays clean
            var label = B.Text(B.Child("SH_Tab", root), Loc.T(key), T.titleFont, null, 36, Cream, FontStyles.Normal);
            B.Stretch(label.rectTransform, 92, 18, 12, 14);
            SetKey(label.gameObject.AddComponent<LocalizedText>(), key);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = bg; btn.transition = Selectable.Transition.None;
            var v = root.gameObject.AddComponent<ShopTabView>();
            var so = new SerializedObject(v); so.FindProperty("category").enumValueIndex = (int)c; so.ApplyModifiedPropertiesWithoutUndo();
            B.SetRef(v, "button", btn); B.SetRef(v, "background", bg); B.SetRef(v, "glow", glow); B.SetRef(v, "label", label);
            B.SetRef(v, "selectedSprite", B.Sp(MS.TabSelected)); B.SetRef(v, "normalSprite", B.Sp(MS.TabNormal));
            return v;
        }

        // ==================================================================== message popup
        static ShopMessagePopup BuildMessage(RectTransform layer)
        {
            var root = S.PopupShell(layer, MessageName, new Vector2(820, 700), "shop_title", T, out var panel, out var header, out var content, out var close);
            Dim(root, 0.72f);
            var title = header.Find("ST_Title").GetComponent<TextMeshProUGUI>();
            Object.DestroyImmediate(title.GetComponent<LocalizedText>());
            B.SetRef(root.GetComponent<UIPopup>(), "content", null);
            var icon = B.Img(B.Child("Icon", content), B.Sp(MS.Coin), Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -230), new Vector2(170, 170));
            var body = B.Text(B.Child("ST_Body", content), "", T.bodyFont, null, 40, Cream, FontStyles.Normal);
            B.Place(body.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -410), new Vector2(700, 150));
            body.textWrappingMode = TextWrappingModes.Normal;
            var action = S.ButtonShell(content, "ActionButton", A.BtnPrimary, new Vector2(460, 140));
            B.Place(action, new Vector2(0.5f, 0f), new Vector2(0, 100), new Vector2(460, 140));
            var al = B.Text(B.Child("ST_Primary", action.Find("Body") as RectTransform), "", T.titleFont, null, 54, new Color(0.42f, 0.22f, 0.08f), FontStyles.Normal);
            B.Stretch(al.rectTransform, 30, 22, 30, 12);
            var v = root.gameObject.AddComponent<ShopMessagePopup>();
            B.SetRef(v, "popup", root.GetComponent<UIPopup>()); B.SetRef(v, "title", title); B.SetRef(v, "body", body); B.SetRef(v, "icon", icon);
            B.SetRef(v, "actionButton", action.GetComponent<Button>()); B.SetRef(v, "actionLabel", al);
            return v;
        }

        // ==================================================================== confirmation / success popups
        static void Press(UIButtonFeedback fb)
        {
            var so = new SerializedObject(fb);
            so.FindProperty("pressScale").floatValue = 0.94f; so.FindProperty("pressDuration").floatValue = 0.08f; so.FindProperty("releaseDuration").floatValue = 0.12f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Dim(RectTransform popupRoot, float alpha)
        {
            var closeImg = popupRoot.Find("Panel/CloseButton")?.GetComponent<Image>();
            if (closeImg != null) closeImg.sprite = B.Sp(MS.Close); // shop popups use the pack's Close button
            var dim = popupRoot.Find("Dimmer").GetComponent<Image>();
            var c = dim.color; c.a = alpha; dim.color = c;
        }

        static DailyRewardCardView RewardCard(RectTransform row, int i, Vector2 size)
        {
            var root = B.Child("Reward" + i, row); root.sizeDelta = size;
            var glow = B.Img(B.Child("Glow", root), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.45f, 0.45f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 26), new Vector2(size.x * 1.3f, size.x * 1.3f));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var icon = Pic(root, "Icon", MS.Coin, new Vector2(0, 26), new Vector2(size.x * 0.68f, size.x * 0.68f));
            var amount = Txt(root, "DR_Amount", "×1", true, 44, Cream, new Vector2(0.5f, 0.5f), new Vector2(0, -size.y * 0.33f), new Vector2(size.x, 64));
            var v = root.gameObject.AddComponent<DailyRewardCardView>();
            B.SetRef(v, "icon", icon); B.SetRef(v, "glow", glow); B.SetRef(v, "amount", amount);
            return v;
        }

        static RectTransform Row(RectTransform parent, string name, Vector2 pos, Vector2 size, float spacing)
        {
            var row = B.Child(name, parent); B.Place(row, new Vector2(0.5f, 1f), pos, size);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing; h.childAlignment = TextAnchor.MiddleCenter; h.childControlWidth = h.childControlHeight = false; h.childForceExpandWidth = h.childForceExpandHeight = false;
            return row;
        }

        static void SetIcons(Object v)
        {
            B.SetRef(v, "coinIcon", B.Sp(MS.Coin)); B.SetRef(v, "undoIcon", B.Sp(F.IconUndo));
            B.SetRef(v, "shuffleIcon", B.Sp(F.IconShuffle)); B.SetRef(v, "magicIcon", B.Sp(F.IconMagic));
        }

        static ShopConfirmPopup BuildConfirm(RectTransform layer)
        {
            // compact and without repeats: title plate (no big star) → product name → its reward card(s) → price → Cancel / Buy
            var root = S.PopupShell(layer, ConfirmName, new Vector2(860, 880), "shop_confirm_title", T, out var panel, out var header, out var content, out var close);
            Dim(root, 0.7f);
            B.SetRef(root.GetComponent<UIPopup>(), "content", null);
            var headerStar = header.Find("Star"); if (headerStar != null) headerStar.gameObject.SetActive(false);
            var art = Pic(content, "Artwork", A.CoinPouch, Vector2.zero, new Vector2(220, 220)); B.Place(art.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -260), new Vector2(220, 220));
            art.gameObject.SetActive(false); // the reward card already shows the item: no duplicate picture
            var name = Txt(content, "SH_Name", "Pack", true, 48, Cream, new Vector2(0.5f, 1f), new Vector2(0, -215), new Vector2(780, 70));
            var row = Row(content, "RewardRow", new Vector2(0, -400), new Vector2(780, 220), 8);
            var cards = new Object[4];
            for (int i = 0; i < 4; i++) cards[i] = RewardCard(row, i, new Vector2(170, 200));
            var priceBox = B.Child("Price", content); B.Place(priceBox, new Vector2(0.5f, 1f), new Vector2(0, -590), new Vector2(560, 84));
            var coin = Pic(priceBox, "CoinIcon", MS.Coin, Vector2.zero, new Vector2(70, 70));
            B.Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(150, 2), new Vector2(70, 70));
            var price = B.Text(B.Child("SH_PriceLine", priceBox), "150", T.titleFont, null, 56, Cream, FontStyles.Normal); B.Stretch(price.rectTransform);
            var notice = Txt(content, "SH_Notice", "Demo Purchase — No real payment", false, 32, new Color(1f, 0.86f, 0.55f), new Vector2(0.5f, 1f), new Vector2(0, -650), new Vector2(780, 52));
            var ok = S.ButtonShell(content, "ConfirmButton", A.BtnPrimary, new Vector2(340, 140));
            B.Place(ok, new Vector2(0.5f, 0f), new Vector2(180, 104), new Vector2(340, 140)); Press(ok.GetComponent<UIButtonFeedback>());
            var okLabel = B.Text(B.Child("ST_Primary", ok.Find("Body") as RectTransform), "Buy", T.titleFont, null, 56, new Color(0.42f, 0.22f, 0.08f), FontStyles.Normal);
            B.Stretch(okLabel.rectTransform, 30, 24, 30, 12);
            var cancel = S.ButtonShell(content, "CancelButton", A.BtnSecondary, new Vector2(340, 140));
            B.Place(cancel, new Vector2(0.5f, 0f), new Vector2(-180, 104), new Vector2(340, 140)); Press(cancel.GetComponent<UIButtonFeedback>());
            var cl = B.Text(B.Child("ST_Button", cancel.Find("Body") as RectTransform), Loc.T("cancel"), T.titleFont, null, 48, Cream, FontStyles.Normal);
            B.Stretch(cl.rectTransform, 30, 24, 30, 12);
            var lt = cl.gameObject.AddComponent<LocalizedText>(); SetKey(lt, "cancel");
            // processing overlay (spinner): blocks the buttons while the provider answers
            var proc = B.Img(B.Child("Processing", panel), null, new Color(0.08f, 0.04f, 0.14f, 0.55f), raycast: true); B.Stretch(proc.rectTransform, 30, 30, 30, 30);
            var spinner = Pic(proc.rectTransform, "Spinner", A.Star, new Vector2(0, -40), new Vector2(130, 130)); // a star: its rotation reads clearly
            var procLabel = Txt(proc.rectTransform, "SH_Processing", "Processing...", false, 38, Cream, new Vector2(0.5f, 0.5f), new Vector2(0, -160), new Vector2(700, 60));
            proc.gameObject.SetActive(false);
            var v = root.gameObject.AddComponent<ShopConfirmPopup>();
            B.SetRef(v, "popup", root.GetComponent<UIPopup>()); B.SetRef(v, "artwork", art); B.SetRef(v, "productName", name);
            SetArray(v, "rewards", cards); B.SetRef(v, "rewardRow", row);
            B.SetRef(v, "price", price); B.SetRef(v, "priceCoin", coin); B.SetRef(v, "demoNotice", notice);
            B.SetRef(v, "confirmButton", ok.GetComponent<Button>()); B.SetRef(v, "confirmLabel", okLabel);
            B.SetRef(v, "cancelButton", cancel.GetComponent<Button>()); B.SetRef(v, "closeButton", close);
            B.SetRef(v, "processing", proc.gameObject); B.SetRef(v, "spinner", spinner.rectTransform); B.SetRef(v, "processingLabel", procLabel);
            SetIcons(v);
            return v;
        }

        static ShopSuccessPopup BuildSuccess(RectTransform layer, VfxPool pool, AudioManager audio)
        {
            var root = S.PopupShell(layer, SuccessName, new Vector2(880, 1120), "shop_purchase_done", T, out var panel, out var header, out var content, out var close);
            Dim(root, 0.72f);
            B.SetRef(root.GetComponent<UIPopup>(), "content", null);
            var title = header.Find("ST_Title").GetComponent<TextMeshProUGUI>();
            Object.DestroyImmediate(title.GetComponent<LocalizedText>());
            // tap anywhere on the panel to skip the reveal (the reward is already saved)
            var skipImg = B.Img(B.Child("SkipArea", content), null, new Color(1f, 1f, 1f, 0f), raycast: true); B.Stretch(skipImg.rectTransform);
            var skip = skipImg.gameObject.AddComponent<Button>(); skip.targetGraphic = skipImg; skip.transition = Selectable.Transition.None;
            var cat = Pic(panel, "WizardCat", F.CatCelebration, Vector2.zero, new Vector2(300, 300));
            B.Place(cat.rectTransform, new Vector2(0.5f, 1f), new Vector2(-300, 120), new Vector2(260, 260));
            cat.transform.SetSiblingIndex(header.GetSiblingIndex());
            var glow = B.Img(B.Child("Glow", content), B.Sp(PA.Glow), new Color(1f, 0.85f, 0.45f, 0.7f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -330), new Vector2(560, 560));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var ribbon = Pic(content, "Ribbon", F.Ribbon, Vector2.zero, new Vector2(720, 150));
            B.Place(ribbon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -470), new Vector2(720, 150));
            var chest = Pic(content, "Chest", F.ChestOpen, Vector2.zero, new Vector2(300, 300));
            B.Place(chest.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -320), new Vector2(300, 300));
            B.Sparkle(content, MS.SparkleMedium, new Vector2(-230, 40), 40, new Color(1f, 0.9f, 0.6f, 0.95f), 2.2f);
            B.Sparkle(content, MS.SparkleMedium, new Vector2(240, 80), 32, new Color(1f, 0.9f, 0.6f, 0.95f), 2.8f);
            var row = Row(content, "RewardRow", new Vector2(0, -690), new Vector2(820, 220), 6);
            var cards = new Object[5];
            for (int i = 0; i < 5; i++) cards[i] = RewardCard(row, i, new Vector2(156, 210));
            var demo = Txt(content, "SH_Notice", "Demo Purchase — No real payment", false, 32, new Color(1f, 0.86f, 0.55f), new Vector2(0.5f, 1f), new Vector2(0, -846), new Vector2(780, 52));
            var cont = S.ButtonShell(content, "ContinueButton", A.BtnPrimary, new Vector2(460, 140));
            B.Place(cont, new Vector2(0.5f, 0f), new Vector2(0, 100), new Vector2(460, 140)); Press(cont.GetComponent<UIButtonFeedback>());
            var cl = B.Text(B.Child("ST_Primary", cont.Find("Body") as RectTransform), Loc.T("daily_continue"), T.titleFont, null, 56, new Color(0.42f, 0.22f, 0.08f), FontStyles.Normal);
            B.Stretch(cl.rectTransform, 30, 24, 30, 12);
            SetKey(cl.gameObject.AddComponent<LocalizedText>(), "daily_continue");
            var fly = B.Child("FlyLayer", root); B.Stretch(fly);
            var flyers = new Object[12];
            for (int i = 0; i < flyers.Length; i++)
            {
                var f = B.Img(B.Child("Flyer", fly), B.Sp(MS.Coin), Color.white, preserve: true);
                B.Place(f.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(88, 88));
                f.gameObject.SetActive(false);
                flyers[i] = f;
            }
            var v = root.gameObject.AddComponent<ShopSuccessPopup>();
            B.SetRef(v, "popup", root.GetComponent<UIPopup>()); B.SetRef(v, "cat", cat.rectTransform); B.SetRef(v, "chest", chest.rectTransform);
            B.SetRef(v, "glow", glow); B.SetRef(v, "title", title); B.SetRef(v, "demoTag", demo);
            SetArray(v, "cards", cards); B.SetRef(v, "cardRow", row);
            B.SetRef(v, "continueButton", cont.GetComponent<Button>()); B.SetRef(v, "skipArea", skip);
            SetArray(v, "flyers", flyers);
            SetIcons(v);
            B.SetRef(v, "pool", pool);
            B.SetRef(v, "sparkleFx", AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath("VFX_TileUnlock"))?.GetComponent<VfxEffect>());
            B.SetRef(v, "confettiFx", AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath("VFX_ResultConfetti"))?.GetComponent<VfxEffect>());
            B.SetRef(v, "audioManager", audio);
            return v;
        }

        // ==================================================================== entry points
        static void Opener(RectTransform rt, ShopController shop, ShopCategory tab, Graphic target, RectTransform body)
        {
            var btn = rt.gameObject.AddComponent<Button>(); btn.targetGraphic = target; btn.transition = Selectable.Transition.None;
            var fb = rt.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", body);
            var o = rt.gameObject.AddComponent<ShopOpenButton>();
            B.SetRef(o, "shop", shop); B.SetRef(o, "button", btn);
            var so = new SerializedObject(o); so.FindProperty("tab").enumValueIndex = (int)tab; so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Header Shop button (top right, next to the coin bar): the shop bag on a gold circle.</summary>
        static void HomeShopButton(RectTransform home, ShopController shop)
        {
            var root = B.Child(HomeButtonName, home);
            B.Place(root, new Vector2(1f, 1f), new Vector2(-96, -96), new Vector2(136, 136)); // top-right corner, the coin bar tucked under it
            var circle = B.Img(B.Child("Circle", root), B.Sp(A.HomeGoldCircle), Color.white, raycast: true, preserve: true);
            B.Stretch(circle.rectTransform);
            var icon = B.Img(B.Child("Icon", root), B.Sp(MS.ShopIcon), Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(96, 96));
            Opener(root, shop, ShopCategory.Bundles, circle, root);
        }

        static void CoinPlus(RectTransform hud, ShopController shop)
        {
            var root = B.Child(PlusName, hud); B.Place(root, new Vector2(1f, 0.5f), new Vector2(2, 0), new Vector2(74, 74));
            var img = B.Img(root, B.Sp(MS.Plus), Color.white, raycast: true, preserve: true);
            Opener(root, shop, ShopCategory.Coins, img, root);
        }

        static void GameplayShopButton(RectTransform gameplay, ShopController shop)
        {
            var root = B.Child(HomeButtonName, gameplay);
            B.Place(root, new Vector2(1f, 1f), new Vector2(-86, -84), new Vector2(124, 124)); // top-right corner, over the end of the coin bar
            var frame = B.Img(root, B.Sp(A.HomeGoldCircle), Color.white, raycast: true, preserve: true); // same gold Shop button as Home
            var icon = B.Img(B.Child("Icon", root), B.Sp(MS.ShopIcon), Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(84, 84));
            Opener(root, shop, ShopCategory.Boosters, frame, root);
        }

        // ==================================================================== gameplay header
        /// <summary>
        /// Gameplay header (same language as Home): Settings top-left, the level plate centred, and on the right the coin bar with the
        /// gold Shop circle drawn over its end. The cauldron badge and the Magic Progress bar are hidden (their logic keeps
        /// running), the tray moves up into the freed band and the board grows by the same amount. Idempotent.
        /// </summary>
        public static void LayoutGameplayHeader(RectTransform gameplay)
        {
            if (gameplay == null) return;
            foreach (var n in new[] { "CauldronArea", "ProgressBar", "ProgressLabel" })
            {
                var t = gameplay.Find(n);
                if (t != null) t.gameObject.SetActive(false);
            }
            var settings = gameplay.Find("SettingsButton") as RectTransform;
            if (settings != null) B.Place(settings, new Vector2(0f, 1f), new Vector2(86, -84), new Vector2(124, 124));
            var plate = gameplay.Find("LevelPlate") as RectTransform;
            if (plate != null) B.Place(plate, new Vector2(0.5f, 1f), new Vector2(0, -84), new Vector2(330, 124)); // centred (its label auto-sizes)
            var shopBtn = gameplay.Find(HomeButtonName) as RectTransform;
            if (shopBtn != null) B.Place(shopBtn, new Vector2(1f, 1f), new Vector2(-86, -84), new Vector2(124, 124));
            var hud = gameplay.Find(PotionPalsDailyRewardBuilder.HudName) as RectTransform;
            if (hud == null) hud = (RectTransform)PotionPalsDailyRewardBuilder.BuildCoinHud(gameplay, PotionPalsArtPipeline.CreateTheme()).transform;
            hud.anchorMin = hud.anchorMax = new Vector2(1f, 1f); hud.anchoredPosition = new Vector2(-228, -84); hud.sizeDelta = new Vector2(276, 96); // clear of the centred plate; the amount auto-sizes
            if (shopBtn != null) hud.SetSiblingIndex(shopBtn.GetSiblingIndex()); // the Shop circle draws over the bar's end
            // no coin bar (nor its Shop circle) during a level: boosters show a "+" when empty, which opens the Boosters tab
            hud.gameObject.SetActive(false);
            if (shopBtn != null) shopBtn.gameObject.SetActive(false);
            // the freed band: the tray moves up, the board (rect-fitted tiles) and its shade grow upwards
            var tray = gameplay.Find("Tray") as RectTransform;
            if (tray != null) tray.anchoredPosition = new Vector2(0f, -240f);
            var board = gameplay.Find("Board") as RectTransform;
            if (board != null) board.offsetMax = new Vector2(board.offsetMax.x, -348f);
            var shade = gameplay.Find("BoardShade") as RectTransform;
            if (shade != null) shade.offsetMax = new Vector2(shade.offsetMax.x, -290f);
            var combo = gameplay.Find("ComboText") as RectTransform;
            if (combo != null) combo.anchoredPosition = new Vector2(0f, -420f); // just below the tray
        }

        [MenuItem("Tools/Potion Pals/Gameplay/Apply Gameplay Header (Settings left, Coin bar + Shop right)", priority = 30)]
        public static void LayoutGameplayHeaderMenu()
        {
            var scene = EditorSceneManager.GetActiveScene();
            var ui = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "UIRoot");
            var gameplay = ui != null ? ui.transform.Find("SafeArea/Screen_Gameplay") as RectTransform : null;
            if (gameplay == null) { Debug.LogWarning("[PotionPals] Screen_Gameplay not found in the open scene"); return; }
            LayoutGameplayHeader(gameplay);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PotionPals] Gameplay header applied in " + scene.path);
        }

        // ==================================================================== helpers
        static void SetKey(LocalizedText lt, string key)
        {
            var so = new SerializedObject(lt); so.FindProperty("key").stringValue = key; so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
