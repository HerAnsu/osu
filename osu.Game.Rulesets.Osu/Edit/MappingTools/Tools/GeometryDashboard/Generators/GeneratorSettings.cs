// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class GeneratorSettings : ICloneable
    {
        public RelevantObjectsGenerator? Generator { get; set; }

        public BindableBool IsActive { get; } = new(false);
        public BindableBool IsSequential { get; } = new(false);
        public BindableBool IsDeep { get; } = new(false);
        public BindableDouble RelevancyRatio { get; } = new(0.8) { MinValue = 0.1, MaxValue = 1, Precision = 0.05 };
        public BindableBool GeneratesInheritable { get; } = new(true);

        public BindableBool PredicateNeedSelected { get; } = new(false);
        public BindableBool PredicateNeedLocked { get; } = new(false);
        public BindableBool PredicateNeedGeneratedByThis { get; } = new(false);
        public BindableBool PredicateNeedGeneratedNotByThis { get; } = new(false);

        public SelectionPredicateCollection InputPredicate { get; set; } = new();

        protected internal virtual SelectionPredicateCollection PrimaryPredicateCollection => InputPredicate;

        public GeneratorSettings()
        {
            setupPredicateSync();
        }

        public GeneratorSettings(RelevantObjectsGenerator? generator)
        {
            Generator = generator;
            setupPredicateSync();
        }

        private bool isSyncing;

        private void setupPredicateSync()
        {
            PredicateNeedSelected.BindValueChanged(_ => syncPredicates());
            PredicateNeedLocked.BindValueChanged(_ => syncPredicates());

            PredicateNeedGeneratedByThis.BindValueChanged(val =>
            {
                if (isSyncing) return;
                if (val.NewValue && PredicateNeedGeneratedNotByThis.Value)
                {
                    isSyncing = true;
                    try { PredicateNeedGeneratedNotByThis.Value = false; }
                    finally { isSyncing = false; }
                }
                syncPredicates();
            });

            PredicateNeedGeneratedNotByThis.BindValueChanged(val =>
            {
                if (isSyncing) return;
                if (val.NewValue && PredicateNeedGeneratedByThis.Value)
                {
                    isSyncing = true;
                    try { PredicateNeedGeneratedByThis.Value = false; }
                    finally { isSyncing = false; }
                }
                syncPredicates();
            });
        }

        public void SyncFromPredicates()
        {
            if (isSyncing) return;

            isSyncing = true;
            try
            {
                var primary = PrimaryPredicateCollection;
                var first = primary.Predicates.Count > 0 ? primary.Predicates[0] : null;
                PredicateNeedSelected.Value = first?.NeedSelected ?? false;
                PredicateNeedLocked.Value = first?.NeedLocked ?? false;
                PredicateNeedGeneratedByThis.Value = first?.NeedGeneratedByThis ?? false;
                PredicateNeedGeneratedNotByThis.Value = first?.NeedGeneratedNotByThis ?? false;
            }
            finally
            {
                isSyncing = false;
            }
        }

        private void syncPredicates()
        {
            if (isSyncing) return;

            var primary = PrimaryPredicateCollection;

            bool anyFlagSet = PredicateNeedSelected.Value || PredicateNeedLocked.Value ||
                              PredicateNeedGeneratedByThis.Value || PredicateNeedGeneratedNotByThis.Value;

            if (anyFlagSet)
            {
                if (primary.Predicates.Count == 0)
                    primary.Predicates.Add(new SelectionPredicate());

                var p = primary.Predicates[0];
                p.NeedSelected = PredicateNeedSelected.Value;
                p.NeedLocked = PredicateNeedLocked.Value;
                p.NeedGeneratedByThis = PredicateNeedGeneratedByThis.Value;
                p.NeedGeneratedNotByThis = PredicateNeedGeneratedNotByThis.Value;
            }
            else if (primary.Predicates.Count > 0)
            {
                var p = primary.Predicates[0];
                p.NeedSelected = false;
                p.NeedLocked = false;
                p.NeedGeneratedByThis = false;
                p.NeedGeneratedNotByThis = false;

                if (p.MinRelevancy <= 0 && primary.Predicates.Count == 1)
                {
                    primary.Predicates.Clear();
                }
            }
        }

        /// <summary>
        /// Fluent configuration helper to set common generator options in a single call.
        /// </summary>
        public GeneratorSettings Configure(
            bool isActive = false,
            bool isSequential = false,
            bool isDeep = false,
            double relevancyRatio = 0.8,
            bool generatesInheritable = true)
        {
            IsActive.Value = isActive;
            IsSequential.Value = isSequential;
            if (!IsDeep.Disabled)
                IsDeep.Value = isDeep;
            RelevancyRatio.Value = relevancyRatio;
            GeneratesInheritable.Value = generatesInheritable;
            return this;
        }

        /// <summary>
        /// Fluent configuration helper to append an input predicate and synchronize bindings.
        /// </summary>
        public GeneratorSettings AddInputPredicate(
            bool needSelected = false,
            bool needLocked = false,
            bool needGeneratedByThis = false,
            bool needGeneratedNotByThis = false,
            double minRelevancy = 0.0)
        {
            InputPredicate.Predicates.Add(new SelectionPredicate
            {
                NeedSelected = needSelected,
                NeedLocked = needLocked,
                NeedGeneratedByThis = needGeneratedByThis,
                NeedGeneratedNotByThis = needGeneratedNotByThis,
                MinRelevancy = minRelevancy
            });
            SyncFromPredicates();
            return this;
        }

        public void CopyFrom(GeneratorSettings source) => source.CopyTo(this);

        protected virtual void CopyTo(GeneratorSettings target)
        {
            target.IsActive.Value = IsActive.Value;
            target.IsSequential.Value = IsSequential.Value;
            if (!target.IsDeep.Disabled)
                target.IsDeep.Value = IsDeep.Value;
            target.RelevancyRatio.Value = RelevancyRatio.Value;
            target.GeneratesInheritable.Value = GeneratesInheritable.Value;

            target.isSyncing = true;
            try
            {
                target.PredicateNeedSelected.Value = PredicateNeedSelected.Value;
                target.PredicateNeedLocked.Value = PredicateNeedLocked.Value;
                target.PredicateNeedGeneratedByThis.Value = PredicateNeedGeneratedByThis.Value;
                target.PredicateNeedGeneratedNotByThis.Value = PredicateNeedGeneratedNotByThis.Value;
                target.InputPredicate = (SelectionPredicateCollection)InputPredicate.Clone();
            }
            finally
            {
                target.isSyncing = false;
            }
        }

        public virtual object Clone()
        {
            GeneratorSettings clone = new(Generator);
            CopyTo(clone);
            return clone;
        }
    }
}
