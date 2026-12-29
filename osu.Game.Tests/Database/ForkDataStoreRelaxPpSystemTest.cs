// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Database;

namespace osu.Game.Tests.Database
{
    /// <summary>
    /// Verifies that relax SR/PP cache entries are stored separately per Relax PP system,
    /// so switching systems never discards the other system's calculated data.
    /// </summary>
    [TestFixture]
    public class ForkDataStoreRelaxPpSystemTest
    {
        private TemporaryNativeStorage storage = null!;
        private ForkDataStore store = null!;
        private ForkRelaxPpSystem originalSystem;

        [SetUp]
        public void SetUp()
        {
            originalSystem = RelaxPpSystemSelection.Current;
            storage = new TemporaryNativeStorage($"fork-relax-pp-system-{Guid.NewGuid():N}");
            store = new ForkDataStore(storage);
        }

        [TearDown]
        public void TearDown()
        {
            RelaxPpSystemSelection.Current = originalSystem;
            store.Dispose();
            storage.Dispose();
        }

        [Test]
        public void RelaxDataIsStoredPerSystem()
        {
            Guid beatmapId = Guid.NewGuid();

            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.MosuRealistik;
            store.SetRelaxData(beatmapId, 5.5, 400);

            Assert.Multiple(() =>
            {
                Assert.That(store.HasRelaxData(beatmapId), Is.True);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(400));
                Assert.That(store.GetRelaxStarRating(beatmapId), Is.EqualTo(5.5));
            });

            // The vanilla cache is still empty and must not expose the Mosu data.
            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.LazerVanilla;

            Assert.Multiple(() =>
            {
                Assert.That(store.HasRelaxData(beatmapId), Is.False);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(0));
            });

            store.SetRelaxData(beatmapId, 4.5, 250);

            Assert.Multiple(() =>
            {
                Assert.That(store.HasRelaxData(beatmapId), Is.True);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(250));
            });

            // Switching back must not have lost the Mosu data.
            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.MosuRealistik;

            Assert.Multiple(() =>
            {
                Assert.That(store.HasRelaxData(beatmapId), Is.True);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(400));
                Assert.That(store.GetRelaxStarRating(beatmapId), Is.EqualTo(5.5));
            });
        }

        [Test]
        public void RebalanceHasIndependentVersionedCacheWithoutSchemaChange()
        {
            Guid beatmapId = Guid.NewGuid();
            ForkRelaxPpSystem[] systems = { ForkRelaxPpSystem.MosuRealistik, ForkRelaxPpSystem.LazerVanilla,
                ForkRelaxPpSystem.MosuPp, ForkRelaxPpSystem.TazikPp, ForkRelaxPpSystem.MosuPpPrerelease, ForkRelaxPpSystem.MosuPp211 };
            for (int i = 0; i < systems.Length; i++)
            {
                Assert.That((int)systems[i], Is.EqualTo(i));
                RelaxPpSystemSelection.Current = systems[i];
                Assert.That(store.HasRelaxData(beatmapId), Is.False);
                store.SetRelaxData(beatmapId, 5 + i, 100 + i);
            }
            Assert.That(ForkDataStore.GetRelaxCalculationVersion(ForkRelaxPpSystem.MosuPp), Is.EqualTo(40));
            Assert.That(ForkDataStore.GetRelaxCalculationVersion(ForkRelaxPpSystem.TazikPp), Is.EqualTo(44));
            Assert.That(ForkDataStore.GetRelaxCalculationVersion(ForkRelaxPpSystem.MosuPpPrerelease), Is.EqualTo(46));
            Assert.That(ForkDataStore.GetRelaxCalculationVersion(ForkRelaxPpSystem.MosuPp211), Is.EqualTo(52));
            store.Dispose();
            store = new ForkDataStore(storage);
            for (int i = 0; i < systems.Length; i++)
            {
                RelaxPpSystemSelection.Current = systems[i];
                Assert.That(store.HasRelaxData(beatmapId), Is.True);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(100 + i));
                Assert.That(store.GetRelaxStarRating(beatmapId), Is.EqualTo(5 + i));
            }
        }

        [Test]
        public void PerSystemDataSurvivesReload()
        {
            Guid beatmapId = Guid.NewGuid();

            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.MosuRealistik;
            store.SetRelaxData(beatmapId, 5.5, 400);

            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.LazerVanilla;
            store.SetRelaxData(beatmapId, 4.5, 250);

            store.Dispose();
            store = new ForkDataStore(storage);

            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.MosuRealistik;

            Assert.Multiple(() =>
            {
                Assert.That(store.HasRelaxData(beatmapId), Is.True);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(400));
            });

            RelaxPpSystemSelection.Current = ForkRelaxPpSystem.LazerVanilla;

            Assert.Multiple(() =>
            {
                Assert.That(store.HasRelaxData(beatmapId), Is.True);
                Assert.That(store.GetRelaxPP(beatmapId), Is.EqualTo(250));
                Assert.That(store.GetRelaxStarRating(beatmapId), Is.EqualTo(4.5));
            });
        }
    }
}
