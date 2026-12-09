using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Daily Magic Rewards sprites (Assets/_PotionPals/Art/UI/DailyRewards/…), drawn with the same anti-aliased SDF pipeline and
    /// palette as the Settings art: purple gift box + separate lid (so it can really open), gold coin, the four day-segment states,
    /// the red notification badge, a magic lantern decoration and a gold highlight ring. Transparent PNGs, no baked text.
    /// The Grand Chest reuses Chest_Closed / Chest_Open; booster icons and the Wizard Cat are the existing production art.
    /// </summary>
    public static partial class PotionPalsSettingsArt
    {
        public const string DailyRoot = PotionPalsPaths.Root + "/Art/UI/DailyRewards";
        static string D(string name) => DailyRoot + "/" + name + ".png";

        public static readonly string GiftBody = D("Daily_Gift_Body"), GiftLid = D("Daily_Gift_Lid"), Coin = D("Icon_Coin"),
                                      DayCompleted = D("Daily_Day_Completed"), DayCurrent = D("Daily_Day_Current"),
                                      DayFuture = D("Daily_Day_Future"), DayGrand = D("Daily_Day_Grand"),
                                      Notification = D("Daily_Notification"), Lantern = D("Daily_Lantern"), HighlightRing = D("Daily_Highlight_Ring"),
                                      HomePedestal = D("Home_Reward_Pedestal"), HomeGoldCircle = D("Home_Gold_Circle");

        public static string[] DailyAll => new[] { GiftBody, GiftLid, Coin, DayCompleted, DayCurrent, DayFuture, DayGrand, Notification, Lantern, HighlightRing, HomePedestal, HomeGoldCircle };

        [MenuItem("Tools/Potion Pals/Daily Rewards/Generate Daily Rewards Art", priority = 140)]
        public static void GenerateDailyMenu() => Debug.Log("[PotionPals] " + string.Join("\n", GenerateDaily()));

        public static List<string> GenerateDaily()
        {
            var log = new List<string>();
            Write(GiftBody, GiftBodyArt(), 0, log);
            Write(GiftLid, GiftLidArt(), 0, log);
            Write(Coin, CoinArt(256), 0, log);
            Write(DayCompleted, DaySegment(Mint, H("#8BF0C2"), H("#2E9E6C"), GoldLight, GoldDark, 6f), 0, log);
            Write(DayCurrent, DaySegment(H("#F0B547"), H("#FFE7A3"), H("#B9761F"), Cream, GoldEdge, 7f), 0, log);
            Write(DayFuture, DaySegment(H("#2F1C4F"), H("#47307A"), H("#1F1136"), H("#8C66C8"), H("#4A2E78"), 5f), 0, log);
            Write(DayGrand, DaySegment(H("#6A33A8"), H("#A468E0"), H("#40206A"), GoldLight, GoldEdge, 12f), 0, log);
            Write(Notification, NotificationArt(128), 0, log);
            Write(Lantern, LanternArt(192, 320), 0, log);
            Write(HighlightRing, RingArt(256), 0, log);
            Write(HomePedestal, PedestalArt(256), 0, log);
            Write(HomeGoldCircle, GoldCircleArt(256), 0, log);
            AssetDatabase.SaveAssets();
            log.Add("Daily Rewards art: " + DailyAll.Length + " sprites in " + DailyRoot);
            return log;
        }

        // ==================================================================== gift (body + separate lid)
        static Canvas GiftBodyArt()
        {
            int w = 256, h = 224;
            var c = new Canvas(w, h);
            float cx = w / 2f, cy = 100f;
            Sdf box = (x, y) => RBox(x, y, cx, cy, 104, 92, 26);
            c.Fill(Shift(box, 0, -8), A(Ink, 0.45f), 5f);                                       // contact shadow
            c.Fill(box, H("#2A1446"));                                                           // deep outline
            c.Fill(Grow(box, -5), VGrad(H("#6A2FA6"), H("#B67AEA"), cy - 92, cy + 92));         // purple face
            c.Fill((x, y) => Mathf.Max(RBox(x, y, cx - 54, cy + 38, 30, 34, 18), Grow(box, -12)(x, y)), A(Color.white, 0.16f), 3f); // soft highlight
            Sdf ribbon = (x, y) => RBox(x, y, cx, cy, 24, 92, 4);
            Sdf ribbonIn = (x, y) => Mathf.Max(ribbon(x, y), Grow(box, -5)(x, y));
            c.Fill(ribbonIn, VGrad(GoldDark, GoldLight, cy - 92, cy + 92));                     // gold ribbon
            c.Fill((x, y) => Mathf.Max(RBox(x, y, cx - 10, cy, 5, 88, 3), ribbonIn(x, y)), A(Color.white, 0.25f), 2f);
            var star = StarPts(cx, cy + 4, 40, 18);
            Sdf emblem = (x, y) => Poly(x, y, star) - 5f;
            c.Fill(Shift(emblem, 0, -4), A(GoldEdge, 0.6f), 2f);
            c.Fill(emblem, GoldEdge);
            c.Fill(Grow(emblem, -4), VGrad(H("#E9A53A"), H("#FFF1B8"), cy - 40, cy + 44));      // star emblem
            return c;
        }

        static Canvas GiftLidArt()
        {
            int w = 288, h = 176;
            var c = new Canvas(w, h);
            float cx = w / 2f, cy = 52f;
            Sdf band = (x, y) => RBox(x, y, cx, cy, 124, 36, 22);
            c.Fill(Shift(band, 0, -6), A(Ink, 0.4f), 4f);
            c.Fill(band, H("#2A1446"));
            c.Fill(Grow(band, -5), VGrad(H("#7C3BBE"), H("#C690F2"), cy - 36, cy + 36));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, cx, cy + 16, 110, 8, 8), Grow(band, -8)(x, y)), A(Color.white, 0.22f), 2f);
            Sdf rib = (x, y) => Mathf.Max(RBox(x, y, cx, cy, 26, 36, 3), Grow(band, -5)(x, y));
            c.Fill(rib, VGrad(GoldDark, GoldLight, cy - 36, cy + 36));
            // bow: two loops + tails + knot
            Sdf loopL = (x, y) => Ellipse(x, y, cx - 40, cy + 66, 40, 26, 28f);
            Sdf loopR = (x, y) => Ellipse(x, y, cx + 40, cy + 66, 40, 26, -28f);
            Sdf bow = Union(loopL, loopR);
            c.Fill(Shift(bow, 0, -4), A(GoldEdge, 0.55f), 3f);
            c.Fill(bow, GoldEdge);
            c.Fill(Grow(bow, -5), VGrad(H("#E3A23A"), H("#FFE9A6"), cy + 40, cy + 96));
            c.Fill((x, y) => Ellipse(x, y, cx - 40, cy + 66, 16, 7, 28f), A(GoldDark, 0.85f));   // loop holes (shaded)
            c.Fill((x, y) => Ellipse(x, y, cx + 40, cy + 66, 16, 7, -28f), A(GoldDark, 0.85f));
            Sdf knot = (x, y) => Circle(x, y, cx, cy + 58, 19);
            c.Fill(knot, GoldEdge);
            c.Fill(Grow(knot, -4), VGrad(H("#E9A53A"), H("#FFF1B8"), cy + 40, cy + 76));
            return c;
        }

        // ==================================================================== coin
        static Canvas CoinArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 4;
            c.Fill((x, y) => Circle(x, y, cx, cy - 10, 108), A(Ink, 0.35f), 5f);
            c.Fill((x, y) => Circle(x, y, cx, cy - 8, 108), H("#A9661C"));                   // coin edge (thickness)
            c.Fill((x, y) => Circle(x, y, cx, cy, 108), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, 103), VGrad(H("#E39A2E"), H("#FFE38A"), cy - 103, cy + 103));
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 80)) - 4f, A(H("#B8711F"), 0.85f)); // inner rim line
            var star = StarPts(cx, cy - 2, 54, 24);
            Sdf emblem = (x, y) => Poly(x, y, star) - 5f;
            c.Fill(Shift(emblem, 0, -4), A(H("#9A5A16"), 0.7f), 2f);
            c.Fill(emblem, VGrad(H("#F3B84A"), H("#FFF4C2"), cy - 54, cy + 54));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx - 30, cy + 44, 52), Circle(x, y, cx, cy, 98)), A(Color.white, 0.24f), 3f); // sheen
            return c;
        }

        // ==================================================================== day segments / badge / decorations
        static Canvas DaySegment(Color face, Color faceTop, Color lip, Color rim, Color rimDark, float rimWidth)
        {
            int w = 224, h = 264;
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f + 6, w / 2f - 12, h / 2f - 18, 40);
            c.Fill(Shift(box, 0, -10), A(Ink, 0.45f), 5f);
            c.Fill(Shift(box, 0, -7), lip);                                                    // 3D lip
            c.Fill(box, rimDark);
            c.Fill(Grow(box, -2.5f), VGrad(rimDark, rim, h / 2f - 120, h / 2f + 130));         // rim
            c.Fill(Grow(box, -rimWidth), VGrad(face, faceTop, h / 2f - 110, h / 2f + 120));    // face
            c.Fill((x, y) => Mathf.Max(RBox(x, y, w / 2f, h / 2f + 82, w / 2f - 40, 22, 22), Grow(box, -rimWidth - 4)(x, y)), A(Color.white, 0.2f), 3f);
            return c;
        }

        static Canvas NotificationArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 2, r = 54;
            c.Fill((x, y) => Circle(x, y, cx, cy - 5, r), A(Ink, 0.45f), 3f);
            c.Fill((x, y) => Circle(x, y, cx, cy, r), Cream);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 6), VGrad(RubyDark, H("#F06A82"), cy - r, cy + r));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx, cy + 22, r - 20), Circle(x, y, cx, cy, r - 10)), A(Color.white, 0.22f), 2f);
            Sdf bang = Union((x, y) => Capsule(x, y, cx, cy - 4, cx, cy + 28, 8.5f), (x, y) => Circle(x, y, cx, cy - 26, 8.5f));
            c.Fill(Shift(bang, 0, -3), A(RubyDark, 0.7f), 2f);
            c.Fill(bang, Color.white);
            return c;
        }

        static Canvas LanternArt(int w, int h)
        {
            var c = new Canvas(w, h);
            float cx = w / 2f;
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, h - 34, 20)) - 6f, GoldEdge);                       // hanging ring
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, h - 34, 20)) - 3.5f, VGrad(GoldDark, GoldLight, h - 60, h - 10));
            Sdf cap = (x, y) => Poly(x, y, new[] { V(cx - 70, h - 96), V(cx + 70, h - 96), V(cx + 34, h - 56), V(cx - 34, h - 56) }) - 6f;
            c.Fill(cap, GoldEdge); c.Fill(Grow(cap, -4), VGrad(GoldDark, GoldLight, h - 100, h - 52));
            Sdf glass = (x, y) => RBox(x, y, cx, h / 2f - 8, 62, 88, 30);
            c.Fill((x, y) => Circle(x, y, cx, h / 2f - 8, 96), A(H("#D8A6FF"), 0.35f), 40f);                 // soft magic halo
            c.Fill(glass, GoldEdge);
            c.Fill(Grow(glass, -5), VGrad(H("#5A2A8F"), H("#B57BEA"), h / 2f - 96, h / 2f + 80));
            c.Fill((x, y) => Circle(x, y, cx, h / 2f - 14, 34), A(H("#FFF1C9"), 0.95f), 18f);                // glowing core
            var star = StarPts(cx, h / 2f - 14, 26, 11);
            c.Fill((x, y) => Poly(x, y, star) - 2f, A(Color.white, 0.95f));
            c.Fill((x, y) => Mathf.Max(Capsule(x, y, cx - 40, h / 2f - 60, cx - 40, h / 2f + 50, 6), Grow(glass, -6)(x, y)), A(Color.white, 0.3f), 2f); // glass glint
            foreach (float bx in new[] { cx - 34, cx + 34 })                                                // gold frame bars
                c.Fill((x, y) => Mathf.Max(Capsule(x, y, bx, h / 2f - 92, bx, h / 2f + 76, 4), glass(x, y)), A(GoldDark, 0.9f));
            Sdf foot = (x, y) => Poly(x, y, new[] { V(cx - 46, h / 2f - 92), V(cx + 46, h / 2f - 92), V(cx + 64, h / 2f - 124), V(cx - 64, h / 2f - 124) }) - 6f;
            c.Fill(foot, GoldEdge); c.Fill(Grow(foot, -4), VGrad(GoldDark, GoldLight, h / 2f - 128, h / 2f - 88));
            return c;
        }

        /// <summary>Home daily-reward pedestal: a round purple face in a gold ring, standing on a small podium lip (reward sits on it).</summary>
        static Canvas PedestalArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = 140f, r = 100f;
            // podium lip under the disc
            Sdf lip = (x, y) => Ellipse(x, y, cx, 52, 96, 30, 0f);
            c.Fill(Shift(lip, 0, -6), A(Ink, 0.45f), 6f);
            c.Fill(lip, GoldEdge);
            c.Fill(Grow(lip, -4), VGrad(H("#3A1D66"), H("#6A33A8"), 26, 80));
            c.Fill((x, y) => Mathf.Max(Ellipse(x, y, cx, 60, 84, 16, 0f), lip(x, y)), A(GoldLight, 0.55f), 2f);
            // the disc
            c.Fill((x, y) => Circle(x, y, cx, cy - 8, r), A(Ink, 0.45f), 6f);
            c.Fill((x, y) => Circle(x, y, cx, cy - 6, r), H("#2A1446"));
            c.Fill((x, y) => Circle(x, y, cx, cy, r), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 4), VGrad(GoldDark, GoldLight, cy - r, cy + r));            // gold ring
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 14), H("#2E1550"));
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 16), (x, y) =>                                           // purple face, lit from the top
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy - 26) * (y - cy - 26)) / (r - 16);
                return Color.Lerp(H("#A468E0"), H("#3E1F6A"), Mathf.Clamp01(d * 0.85f));
            });
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx, cy + 40, r - 44), Circle(x, y, cx, cy, r - 18)), A(Color.white, 0.14f), 3f);
            return c;
        }

        /// <summary>Gold circle behind the header Shop icon (gold face, darker rim, top gloss).</summary>
        static Canvas GoldCircleArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 4, r = 112f;
            c.Fill((x, y) => Circle(x, y, cx, cy - 10, r), A(Ink, 0.45f), 4f);
            c.Fill((x, y) => Circle(x, y, cx, cy - 8, r), H("#9A5A16"));                                       // lip
            c.Fill((x, y) => Circle(x, y, cx, cy, r), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 4), VGrad(H("#E39A2E"), H("#FFE28F"), cy - r, cy + r));
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, r - 14)) - 2f, A(H("#FFF4C2"), 0.6f), 1.5f);       // inner bevel line
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx, cy + 44, r - 40), Circle(x, y, cx, cy, r - 18)), A(Color.white, 0.25f), 3f);
            return c;
        }

        static Canvas RingArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f;
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 104)) - 14f, A(H("#FFD978"), 0.35f), 12f);    // halo
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 104)) - 6f, VGrad(GoldDark, GoldLight, cy - 110, cy + 110));
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, cx, cy, 104)) - 2f, A(Color.white, 0.55f), 2f);
            return c;
        }
    }
}
