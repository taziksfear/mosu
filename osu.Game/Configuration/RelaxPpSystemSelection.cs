// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Configuration
{
    /// <summary>
    /// Exposes the currently-selected Relax PP system to code without DI access
    /// (difficulty/performance calculators), mirroring the <see cref="Database.ForkDataStore.Instance"/>
    /// static-singleton pattern. Updated from game startup/config change.
    /// </summary>
    public static class RelaxPpSystemSelection
    {
        public static ForkRelaxPpSystem Current { get; set; } = ForkRelaxPpSystem.TazikPp;

        /// <summary>
        /// Whether osu! Relax PP uses a fork-managed calculator instead of upstream lazer.
        /// </summary>
        public static bool UsesManagedRealistik => Current is ForkRelaxPpSystem.MosuRealistik or ForkRelaxPpSystem.MosuPp or ForkRelaxPpSystem.TazikPp;

        public static bool UsesContextualMissEvidence => Current is ForkRelaxPpSystem.TazikPp or ForkRelaxPpSystem.MosuPpPrerelease or ForkRelaxPpSystem.MosuPp211;
    }
}
