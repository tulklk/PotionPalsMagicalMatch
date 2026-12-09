using System;
using PotionPals.Audio;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.Tutorial
{
    /// <summary>When a step becomes active.</summary>
    public enum TutorialTrigger { Immediate, AfterPicks, TrayCountAtLeast, AfterMatches }

    public enum TutorialTargetKind { None, Tiles, FirstSelectableTile, Tray, Booster, Board }

    /// <summary>Actions the input gate lets through while the step is active.</summary>
    [Flags]
    public enum TutorialAction
    {
        None = 0, TargetTiles = 1, AnyTile = 2, Undo = 4, Shuffle = 8, MagicMatch = 16,
        AllBoosters = Undo | Shuffle | MagicMatch, Everything = AnyTile | AllBoosters,
    }

    /// <summary>What finishes a step. Always a verified gameplay event (or the player's tap) — never a timer.</summary>
    public enum TutorialCompletion { TapToContinue, TileArrivedInTray, MatchResolved, BoosterUsed, TrayCountBelow, Never }

    public enum TutorialExpression { Pointing, Happy, Worried, Celebrate }

    public enum SpotlightMode { None, DimAll, Spotlight }

    [Serializable]
    public sealed class TutorialStepDefinition
    {
        public string stepId = "step";
        [Tooltip("Watchers run in parallel with the sequence and fire once when their trigger is met (contextual tips).")]
        public bool parallel;
        public TutorialTrigger trigger = TutorialTrigger.Immediate;
        public int triggerValue;

        [Header("Target")]
        public TutorialTargetKind targetKind = TutorialTargetKind.None;
        public int[] targetTileIds = new int[0];
        public BoosterType targetBooster = BoosterType.None;

        [Header("Input")]
        [Tooltip("False = contextual tip: no dim, nothing is blocked.")]
        public bool restrictInput = true;
        public TutorialAction allowedActions = TutorialAction.None;

        [Header("Presentation")]
        [TextArea(1, 3)] public string dialogue = "";
        public TutorialExpression expression = TutorialExpression.Pointing;
        public SpotlightMode spotlight = SpotlightMode.Spotlight;
        public bool showHand = true;
        [Tooltip("Play the booster unlock reveal for targetBooster when it was unlocked by this level.")]
        public bool unlockPresentation;
        public bool playCue;
        public Sfx cue = Sfx.DialoguePop;

        [Header("Completion")]
        public TutorialCompletion completion = TutorialCompletion.TapToContinue;
        public int completionValue;
        [Tooltip("Also finish when the player picks any tile (non-blocking tips).")]
        public bool completeOnAnyPick;
        [Tooltip("Optional explicit next step id (empty = the next step in the list).")]
        public string nextStepId = "";
    }

    /// <summary>One guided tutorial level (data-driven; authored by PotionPalsFtueBuilder, editable in the Inspector).</summary>
    [CreateAssetMenu(menuName = "Potion Pals/Tutorial Definition", fileName = "TUT_Level")]
    public sealed class TutorialDefinition : ScriptableObject
    {
        public const int CurrentVersion = 2;
        [Tooltip("Authoring version (the FTUE builder migrates older definitions).")]
        public int version; // 0 = authored before versioning (old assets deserialize to 0)
        public int levelNumber = 1;
        [Tooltip("Board played while this level is the guided FTUE level (null = the campaign LevelDefinition). Lets Tutorial L1/L2 use small teaching boards while the mandatory campaign boards stay untouched.")]
        public PotionPals.Gameplay.LevelDefinition level;
        public string title = "Your First Spell";
        [Tooltip("Booster this level introduces (unlock + trial charges).")]
        public BoosterType unlockBooster = BoosterType.None;
        public string victorySubtitle = "Your first spell is complete!";
        public TutorialStepDefinition[] steps = new TutorialStepDefinition[0];

        public int IndexOf(string stepId)
        {
            for (int i = 0; i < steps.Length; i++) if (steps[i] != null && steps[i].stepId == stepId) return i;
            return -1;
        }
    }
}
