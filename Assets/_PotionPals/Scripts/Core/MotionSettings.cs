using DG.Tweening;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>All gameplay motion timings / easings in one tweakable asset (Data/MotionSettings/MS_Default).</summary>
    [CreateAssetMenu(menuName = "Potion Pals/Motion Settings", fileName = "MS_Default")]
    public sealed class MotionSettings : ScriptableObject
    {
        [Tooltip("Bumped by the builder when defaults change (assets below this version get the new defaults).")]
        public int version = 3;

        [Header("Screens")]
        public float screenFade = 0.3f;
        public float transitionCover = 0.38f;
        public float transitionReveal = 0.45f;

        [Header("Board")]
        public float spawnDuration = 0.38f;
        public float spawnStagger = 0.03f;
        public Ease spawnEase = Ease.OutBack;
        public float unblockDuration = 0.2f;
        public float blockedShake = 0.25f;

        [Header("Tile → tray (signature flight)")]
        public float selectDuration = 0.08f;
        public float selectLift = 18f;
        public float selectPunch = 0.12f;
        public float flyDuration = 0.32f;
        public Ease flyEase = Ease.InOutSine;
        public float flyArc = 230f;
        public float flyTilt = 14f;
        public float landingDuration = 0.12f;
        public float trayReorder = 0.18f;
        public Ease trayReorderEase = Ease.OutCubic;

        [Header("Match (≈ 0.48 s)")]
        public float matchPop = 0.08f;
        public float matchConverge = 0.1f;
        public float matchDissolve = 0.3f;
        public float matchVanish = 0.2f;
        public float progressFill = 0.35f;

        [Header("Energy → cauldron")]
        public float energyFlight = 0.55f;
        public float cauldronCharge = 0.35f;

        [Header("Result")]
        public float resultDelay = 0.35f;
        public float victoryRevealDelay = 1.55f;
        public float defeatRevealDelay = 1.1f;
    }
}
