using System.Linq;
using NUnit.Framework;
using PotionPals.Audio;
using PotionPals.EditorTools;
using UnityEditor;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>Background music: Home track + one gameplay track per phase of 4 levels (Fantasy Song Pack).</summary>
    public class MusicPhaseTests
    {
        [TestCase(1, 0), TestCase(4, 0), TestCase(5, 1), TestCase(8, 1), TestCase(9, 2), TestCase(28, 6), TestCase(29, 0), TestCase(0, 0)]
        public void PhaseTrackIndex_FourLevelsPerPhase_WrapsAfterLastTrack(int level, int expected)
        {
            Assert.AreEqual(expected, AudioManager.PhaseTrackIndex(level, 4, 7));
        }

        [Test]
        public void PhaseTrackIndex_NoTracks_IsMinusOne()
        {
            Assert.AreEqual(-1, AudioManager.PhaseTrackIndex(3, 4, 0));
        }

        [Test]
        public void MusicTracks_AllDifferent_Exist_AndStream()
        {
            var all = new[] { PotionPalsAudioSetup.HomeMusic }.Concat(PotionPalsAudioSetup.GameplayPhaseMusic).ToArray();
            Assert.AreEqual(8, all.Length);
            Assert.AreEqual(all.Length, all.Distinct().Count(), "every phase has its own track, none equals the Home track");
            StringAssert.EndsWith("back_to_nature.mp3", PotionPalsAudioSetup.HomeMusic);
            StringAssert.EndsWith("bells_of_winter.mp3", PotionPalsAudioSetup.GameplayPhaseMusic[0]);
            StringAssert.EndsWith("jaunt.mp3", PotionPalsAudioSetup.GameplayPhaseMusic[1]);
            foreach (var path in all)
            {
                Assert.NotNull(AssetDatabase.LoadAssetAtPath<AudioClip>(path), path);
                var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.AreEqual(AudioClipLoadType.Streaming, imp.defaultSampleSettings.loadType, path + ": long songs stream, never decompressed in RAM");
            }
        }
    }
}
