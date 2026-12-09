using System.Collections.Generic;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Magic Profile UI + cosmetic particle sprites (procedural SDF, written once as real assets — never generated at runtime).
    /// Palette: dark #21143D, panel #38205F, secondary #4B3075, lavender #C5A2F2, gold #F4C65C, cream #FFF1D5, green #49BF76.
    /// </summary>
    public static partial class PotionPalsSettingsArt
    {
        public const string ProfileRoot = PotionPalsPaths.Root + "/Art/UI/Profile";
        static string PF(string name) => ProfileRoot + "/" + name + ".png";

        public static readonly string PfPanel = PF("Profile_Panel"), PfSection = PF("Profile_Section"), PfCard = PF("Profile_Card"),
            PfCardBorder = PF("Profile_Card_Border"), PfCardSelected = PF("Profile_Card_Selected"), PfTabActive = PF("Profile_Tab_Active"),
            PfTabInactive = PF("Profile_Tab_Inactive"), PfBtnGold = PF("Profile_Button_Gold"), PfBtnGreen = PF("Profile_Button_Green"),
            PfBtnMuted = PF("Profile_Button_Muted"), PfBtnPurple = PF("Profile_Button_Purple"), PfPill = PF("Profile_Pill"), PfGem = PF("Profile_Rarity_Gem"),
            PfEdit = PF("Profile_Icon_Edit"), PfPreviewBg = PF("Profile_Preview_BG"), PfInput = PF("Profile_Input"),
            PfHeader = PF("Profile_Header"), PfStatusBar = PF("Profile_Status_Bar"), PfCheck = PF("Profile_Icon_Check"), PfProgress = PF("Profile_Progress");
        public static readonly string FxSparkle = PF("Fx_Sparkle"), FxLeaf = PF("Fx_Leaf"), FxPetal = PF("Fx_Petal"), FxSnow = PF("Fx_Snow"),
            FxBubble = PF("Fx_Bubble"), FxCrystal = PF("Fx_Crystal"), FxRing = PF("Fx_Ring"), FxAura = PF("Fx_Aura"), FxSweep = PF("Fx_Sweep");

        static readonly Color PfDark = H("#21143D"), PfPanelC = H("#38205F"), PfSecondary = H("#4B3075"), PfLav = H("#C5A2F2"),
            PfGold = H("#F4C65C"), PfCream = H("#FFF1D5"), PfGreen = H("#49BF76");

        public static List<string> GenerateProfile()
        {
            var log = new List<string>();
            Write(PfPanel, ProfilePanelArt(256, 256), 72, log);
            Write(PfSection, RoundCard(160, 160, 40, A(PfLav, 0.55f), PfSecondary, H("#5A3A8C"), 2f), 46, log);
            Write(PfCard, RoundCard(160, 180, 36, H("#7A58AE"), H("#4E3180"), H("#6A48A0"), 3f), 44, log);
            Write(PfCardBorder, RingCard(160, 180, 36, 7f), 44, log);
            Write(PfCardSelected, GlowCard(192, 212, 44), 62, log);
            Write(PfTabActive, Pill(320, 140, PfGold, H("#FFE08A"), H("#E2A53C"), GoldEdge, H("#B9782A")), 0, log, new Vector4(70, 40, 70, 40));
            Write(PfTabInactive, Pill(320, 140, PfSecondary, H("#6A4A9E"), H("#43286C"), H("#24133F"), H("#2E1A50")), 0, log, new Vector4(70, 40, 70, 40));
            Write(PfBtnGold, Pill(320, 160, PfGold, H("#FFE08A"), H("#E09E36"), GoldEdge, H("#B9782A")), 0, log, new Vector4(76, 46, 76, 46));
            Write(PfBtnGreen, Pill(320, 160, PfGreen, H("#7BE09D"), H("#36A862"), H("#1E5A36"), H("#26774A")), 0, log, new Vector4(76, 46, 76, 46));
            Write(PfBtnMuted, Pill(320, 160, H("#6B5A86"), H("#85749E"), H("#594870"), H("#2A1F3A"), H("#3E3252")), 0, log, new Vector4(76, 46, 76, 46));
            Write(PfBtnPurple, Pill(320, 160, PfSecondary, H("#7552AE"), H("#4A2E7A"), H("#24133F"), H("#2E1A50")), 0, log, new Vector4(76, 46, 76, 46));
            Write(PfPill, PillWhite(160, 72), 0, log, new Vector4(36, 30, 36, 30));
            Write(PfGem, GemArt(96), 0, log);
            Write(PfEdit, EditIconArt(128), 0, log);
            Write(PfPreviewBg, PreviewBgArt(256), 0, log);
            Write(PfInput, RoundCard(160, 120, 34, PfLav, H("#1C1033"), H("#2A1A47"), 2f), 44, log);
            Write(PfHeader, Pill(480, 150, PfSecondary, H("#7A55B8"), H("#45297A"), PfGold, H("#B9782A")), 0, log, new Vector4(80, 52, 80, 52));
            Write(PfStatusBar, StatusBarArt(128, 72), 0, log, new Vector4(30, 30, 30, 30));
            Write(PfCheck, CheckArt(96), 0, log);
            Write(PfProgress, ProgressArt(256, 40), 0, log);

            Write(FxSparkle, SparkleArt(96), 0, log);
            Write(FxLeaf, LeafArt(96), 0, log);
            Write(FxPetal, PetalArt(96), 0, log);
            Write(FxSnow, SnowArt(96), 0, log);
            Write(FxBubble, BubbleArt(96), 0, log);
            Write(FxCrystal, CrystalArt(96), 0, log);
            Write(FxRing, RingArt(256, 112, 6f), 0, log);
            Write(FxAura, AuraArt(256), 0, log);
            Write(FxSweep, SweepArt(64, 256), 0, log);
            log.Add("Profile art: 29 sprites in " + ProfileRoot);
            return log;
        }

        // ------------------------------------------------------------------ panels / cards
        static Canvas ProfilePanelArt(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf outer = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 8, h / 2f - 8, 60);
            c.Fill(Shift(outer, 0, -6), A(Ink, 0.5f), 8f);                         // soft drop shadow
            c.Fill(outer, GoldEdge);
            c.Fill(Grow(outer, -3), VGrad(H("#D99A3A"), H("#FFE08A"), 0, h));     // gold rim with a bevel
            c.Fill(Grow(outer, -11), H("#6B4418"));
            Sdf inner = Grow(outer, -13);
            c.Fill(inner, VGrad(PfDark, PfPanelC, 0, h));
            c.Fill(Sub(inner, Shift(inner, 0, -8)), A(PfLav, 0.3f));              // inner top highlight
            return c;
        }

        static Canvas RoundCard(int w, int h, float r, Color edge, Color bottom, Color top, float edgeW)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 4, h / 2f - 4, r);
            c.Fill(Shift(box, 0, -3), A(Ink, 0.35f), 4f);
            c.Fill(box, edge);
            c.Fill(Grow(box, -edgeW), VGrad(bottom, top, 0, h));
            c.Fill(Sub(Grow(box, -edgeW), Shift(Grow(box, -edgeW), 0, -6)), A(Color.white, 0.12f));
            return c;
        }

        static Canvas RingCard(int w, int h, float r, float width)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 4, h / 2f - 4, r);
            c.Fill(Sub(box, Grow(box, -width)), Color.white);                      // tinted by rarity at runtime
            c.Fill(Sub(Grow(box, -1), Grow(box, -3)), A(Color.white, 0.6f));
            return c;
        }

        static Canvas GlowCard(int w, int h, float r)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 22, h / 2f - 22, r - 8);
            c.Fill(Sub(Grow(box, 14), box), A(PfGold, 0.55f), 14f);              // soft outer glow
            c.Fill(Sub(Grow(box, 3), Grow(box, -5)), PfGold);                       // crisp gold outline
            c.Fill(Sub(Grow(box, 1), Grow(box, -2)), A(H("#FFF6C8"), 0.9f));
            return c;
        }

        static Canvas PillWhite(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf body = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 4, h / 2f - 6, h / 2f - 6);
            c.Fill(Shift(body, 0, -3), A(Ink, 0.35f), 3f);
            c.Fill(body, Color.white);
            c.Fill(Sub(body, Shift(body, 0, 6)), A(Color.black, 0.12f));            // a little lower shading (survives tint)
            return c;
        }

        static Canvas GemArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            var outer = new[] { V(m, s - 8), V(s - 10, m + 6), V(m, 8), V(10, m + 6) };
            c.Fill((x, y) => Poly(x, y, outer), A(Ink, 0.6f));
            c.Fill(Grow((x, y) => Poly(x, y, outer), -4), Color.white);
            c.Fill((x, y) => Poly(x, y, new[] { V(m, s - 14), V(s - 18, m + 6), V(m, m + 2), V(18, m + 6) }), A(Color.white, 0.55f));
            c.Fill((x, y) => Poly(x, y, new[] { V(m, m + 2), V(s - 18, m + 6), V(m, 14) }), A(Color.black, 0.18f));
            return c;
        }

        static Canvas EditIconArt(int s)
        {
            var c = new Canvas(s, s);
            Sdf pencil = (x, y) => Capsule(x, y, 40, 40, 92, 92, 13);
            c.Fill(Grow(pencil, 5), PfDark);
            c.Fill(pencil, PfGold);
            c.Fill((x, y) => Capsule(x, y, 82, 82, 92, 92, 13), H("#F07A8A"));      // eraser
            c.Fill((x, y) => Poly(x, y, new[] { V(22, 22), V(48, 30), V(30, 48) }), PfCream); // tip
            c.Fill((x, y) => Capsule(x, y, 46, 50, 84, 88, 3), A(Color.white, 0.45f));
            return c;
        }

        static Canvas PreviewBgArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            c.Fill((x, y) => Circle(x, y, m, m, m - 4), (x, y) =>
            {
                float d = Mathf.Sqrt((x - m) * (x - m) + (y - m) * (y - m)) / (m - 4);
                return Color.Lerp(A(H("#7B54C0"), 0.9f), A(PfDark, 0f), Mathf.SmoothStep(0f, 1f, d));
            }, 2f);
            return c;
        }


        static Canvas StatusBarArt(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf body = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 2, h / 2f - 2, 22);
            c.Fill(body, Color.white);
            c.Fill(Sub(body, Shift(body, 0, -5)), A(Color.white, 0.0f));
            c.Fill(Sub(Grow(body, -2), Shift(Grow(body, -2), 0, 4)), A(Color.black, 0.14f)); // soft lower edge (survives the tint)
            return c;
        }

        static Canvas CheckArt(int s)
        {
            var c = new Canvas(s, s);
            float k = s / 256f;
            c.Fill((x, y) => Mathf.Min(Capsule(x, y, 58 * k, 132 * k, 106 * k, 84 * k, 22 * k), Capsule(x, y, 106 * k, 84 * k, 200 * k, 178 * k, 22 * k)), Color.white, 1.2f);
            return c;
        }

        static Canvas ProgressArt(int w, int h)
        {
            var c = new Canvas(w, h);
            c.Fill((x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 1, h / 2f - 1, 6f), Color.white); // squarer bar (small corner)
            return c;
        }
        // ------------------------------------------------------------------ particles (white / own colours; tinted at runtime)
        static Canvas SparkleArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            c.Fill((x, y) => Circle(x, y, m, m, s * 0.16f), A(Color.white, 0.5f), 10f);
            c.Fill((x, y) => Poly(x, y, new[] { V(m, s - 4), V(m + 7, m + 7), V(s - 4, m), V(m + 7, m - 7), V(m, 4), V(m - 7, m - 7), V(4, m), V(m - 7, m + 7) }), Color.white, 1.5f);
            return c;
        }

        static Canvas LeafArt(int s)
        {
            var c = new Canvas(s, s);
            Sdf leaf = (x, y) => Mathf.Max(Circle(x, y, s * 0.3f, s * 0.5f, s * 0.42f), Circle(x, y, s * 0.7f, s * 0.5f, s * 0.42f));
            c.Fill(leaf, H("#2F8A4E"));
            c.Fill(Grow(leaf, -3), VGrad(H("#4DBF6B"), H("#9BE57C"), s * 0.2f, s * 0.8f));
            c.Fill((x, y) => Capsule(x, y, s * 0.5f, s * 0.16f, s * 0.5f, s * 0.84f, 2f), A(H("#2F8A4E"), 0.8f));
            return c;
        }

        static Canvas PetalArt(int s)
        {
            var c = new Canvas(s, s);
            Sdf petal = (x, y) => Mathf.Min(Ellipse(x, y, s * 0.5f, s * 0.46f, s * 0.26f, s * 0.36f, 0f), Circle(x, y, s * 0.5f, s * 0.72f, s * 0.2f));
            c.Fill(petal, H("#F27AA8"));
            c.Fill(Grow(petal, -3), VGrad(H("#FF9CC2"), H("#FFE0EC"), s * 0.15f, s * 0.85f));
            c.Fill((x, y) => Circle(x, y, s * 0.5f, s * 0.9f, s * 0.07f), A(H("#F27AA8"), 0.0f)); // keep the notch soft
            return c;
        }

        static Canvas SnowArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f, r = s * 0.42f;
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI / 3f;
                float dx = Mathf.Cos(a) * r, dy = Mathf.Sin(a) * r;
                c.Fill((x, y) => Capsule(x, y, m - dx, m - dy, m + dx, m + dy, 4.5f), Color.white);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    float bx = m + sgn * dx * 0.62f, by = m + sgn * dy * 0.62f;
                    float a1 = a + sgn * 0f;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float ba = a1 + (sgn > 0 ? 0f : Mathf.PI) + k * 0.75f;
                        c.Fill((x, y) => Capsule(x, y, bx, by, bx + Mathf.Cos(ba) * s * 0.13f, by + Mathf.Sin(ba) * s * 0.13f, 3f), Color.white);
                    }
                }
            }
            c.Fill((x, y) => Circle(x, y, m, m, 7f), H("#DDF2FF"));
            return c;
        }

        static Canvas BubbleArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            c.Fill((x, y) => Circle(x, y, m, m, m - 6), A(Color.white, 0.18f));
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, m, m, m - 8)) - 3f, A(Color.white, 0.85f));
            c.Fill((x, y) => Ellipse(x, y, m - 14, m + 16, 11, 7, 35f), A(Color.white, 0.95f));
            return c;
        }

        static Canvas CrystalArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            var pts = new[] { V(m, s - 6), V(m + 22, m + 8), V(m + 14, 8), V(m - 14, 8), V(m - 22, m + 8) };
            c.Fill((x, y) => Poly(x, y, pts), H("#7C4FD6"));
            c.Fill(Grow((x, y) => Poly(x, y, pts), -3), VGrad(H("#A77CF2"), H("#F2E2FF"), 8, s - 6));
            c.Fill((x, y) => Poly(x, y, new[] { V(m, s - 12), V(m + 4, m + 4), V(m, 14), V(m - 10, m + 4) }), A(Color.white, 0.5f));
            return c;
        }

        static Canvas RingArt(int s, float radius, float width)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, m, m, radius)) - width * 2.2f, A(Color.white, 0.35f), 8f);
            c.Fill((x, y) => Mathf.Abs(Circle(x, y, m, m, radius)) - width * 0.5f, Color.white, 1.5f);
            // brighter arcs so a rotating ring reads as motion
            c.Fill((x, y) => Mathf.Max(Mathf.Abs(Circle(x, y, m, m, radius)) - width, Arc(x, y, m, m, 90f, 50f, radius - 20, radius + 20)), Color.white, 2f);
            c.Fill((x, y) => Mathf.Max(Mathf.Abs(Circle(x, y, m, m, radius)) - width, Arc(x, y, m, m, 270f, 50f, radius - 20, radius + 20)), Color.white, 2f);
            return c;
        }

        static Canvas AuraArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            c.Fill((x, y) => Circle(x, y, m, m, m - 4), (x, y) =>
            {
                float d = Mathf.Sqrt((x - m) * (x - m) + (y - m) * (y - m)) / (m - 4);
                float ang = Mathf.Atan2(y - m, x - m);
                float band = Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.14f, 2f));      // soft ring
                float wisps = 0.65f + 0.35f * Mathf.Sin(ang * 5f + d * 6f);        // swirling lobes (rotation reads)
                return A(Color.white, band * wisps);
            }, 1f);
            return c;
        }

        static Canvas SweepArt(int w, int h)
        {
            var c = new Canvas(w, h);
            c.Fill((x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f, h / 2f, 0f), (x, y) =>
            {
                float u = Mathf.Abs(x - w / 2f) / (w / 2f), v = Mathf.Abs(y - h / 2f) / (h / 2f);
                return A(Color.white, Mathf.Pow(1f - u, 2f) * (1f - v * v));
            }, 1f);
            return c;
        }
    }
}
