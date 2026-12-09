using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>
    /// Animated avatars are split into plate (static tile) + character (moves) + rim (static, over the character) by
    /// Tools/AvatarLayerSplitter: every animated avatar has its three layers, on the same canvas as its sprite.
    /// </summary>
    public class AvatarLayerTests
    {
        [Test]
        public void AnimatedAvatars_HaveTheirThreeLayers_OnTheSpritesCanvas()
        {
            var cat = PotionPalsProfileBuilder.LoadCatalog();
            Assert.NotNull(cat, PotionPalsProfileBuilder.CatalogPath);
            int layered = 0;
            foreach (var d in cat.items)
            {
                if (d.type != CosmeticType.Avatar || d.animation == null || !d.animation.animated) continue;
                Assert.IsTrue(d.HasLayers, d.id + ": plate, character and rim layers (only the character moves)");
                var size = d.sprite.texture.width;
                foreach (var s in new[] { d.layerPlate, d.layerCharacter, d.layerRim })
                {
                    Assert.AreEqual(size, s.texture.width, d.id + " / " + s.name + ": same canvas as the avatar");
                    Assert.AreEqual(s.texture.width, s.rect.width, s.name + ": a single sprite covering the whole canvas");
                }
                layered++;
            }
            Assert.GreaterOrEqual(layered, 15, "avatar_06..20 animate");
        }
    }
}
