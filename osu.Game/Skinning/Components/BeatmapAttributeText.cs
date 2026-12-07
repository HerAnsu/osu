// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Skinning.Components
{
    [UsedImplicitly]
    public partial class BeatmapAttributeText : FontAdjustableSkinComponent
    {
        public const float DEFAULT_TEXT_SIZE = 40;

        [SettingSource(typeof(BeatmapAttributeTextStrings), nameof(BeatmapAttributeTextStrings.Attribute))]
        public Bindable<BeatmapAttribute> Attribute { get; } = new Bindable<BeatmapAttribute>(BeatmapAttribute.StarRating);

        [SettingSource(typeof(BeatmapAttributeTextStrings), nameof(BeatmapAttributeTextStrings.Template), nameof(BeatmapAttributeTextStrings.TemplateDescription))]
        public Bindable<string> Template { get; } = new Bindable<string>("{Label}: {Value}");

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        private readonly OsuSpriteText text;
        private IBindable<StarDifficulty>? difficultyBindable;
        private CancellationTokenSource? difficultyCancellationSource;
        private ModSettingChangeTracker? modSettingTracker;
        private StarDifficulty? starDifficulty;
        private WorkingBeatmap? lastWorkingBeatmap;
        private IBeatmapInfo? lastBeatmapInfo;
        private int difficultyRequestId;

        private Ruleset? cachedRuleset;
        private string compiledFormat = string.Empty;
        private CompiledToken[] compiledTokens = Array.Empty<CompiledToken>();
        private bool isLoaded;

        public BeatmapAttributeText()
        {
            AutoSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                text = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            compileTemplate();

            Attribute.BindValueChanged(_ =>
            {
                compileTemplate();
                updateText();
            });

            Template.BindValueChanged(_ =>
            {
                compileTemplate();
                updateText();
            });

            ruleset.BindValueChanged(r =>
            {
                cachedRuleset = r.NewValue?.CreateInstance();
                if (isLoaded)
                    Scheduler.AddOnce(updateDifficultyAndText);
            }, true);

            mods.BindValueChanged(m =>
            {
                modSettingTracker?.Dispose();
                modSettingTracker = new ModSettingChangeTracker(m.NewValue)
                {
                    SettingChanged = _ => Scheduler.AddOnce(updateDifficultyAndText)
                };

                if (isLoaded)
                    Scheduler.AddOnce(updateDifficultyAndText);
            }, true);

            beatmap.BindValueChanged(_ => Scheduler.AddOnce(updateDifficultyAndText), true);

            isLoaded = true;
        }

        private void updateDifficultyAndText()
        {
            updateDifficulty();
            updateText();
        }

        private void updateDifficulty()
        {
            int requestId = ++difficultyRequestId;

            difficultyCancellationSource?.Cancel();
            difficultyCancellationSource = new CancellationTokenSource();
            var cancellationToken = difficultyCancellationSource.Token;

            var currentBeatmap = beatmap.Value;
            if (currentBeatmap?.BeatmapInfo == null)
            {
                starDifficulty = null;
                lastWorkingBeatmap = null;
                lastBeatmapInfo = null;
                return;
            }

            var beatmapInfo = currentBeatmap.BeatmapInfo;

            bool beatmapChanged = difficultyBindable == null
                                  || !ReferenceEquals(currentBeatmap, lastWorkingBeatmap)
                                  || !beatmapInfo.Equals(lastBeatmapInfo);

            if (beatmapChanged)
            {
                lastWorkingBeatmap = currentBeatmap;
                lastBeatmapInfo = beatmapInfo;
                starDifficulty = null;

                difficultyBindable?.UnbindAll();
                difficultyBindable = difficultyCache.GetBindableDifficulty(beatmapInfo);
                difficultyBindable.BindValueChanged(d =>
                {
                    if (d.NewValue.PerformanceAttributes != null || starDifficulty == null)
                    {
                        starDifficulty = d.NewValue;
                        updateText();
                    }
                }, true);
            }

            var task = difficultyCache.GetDifficultyAsync(beatmapInfo, ruleset.Value, mods.Value, cancellationToken);
            if (task.IsCompletedSuccessfully)
            {
                if (!cancellationToken.IsCancellationRequested && requestId == difficultyRequestId)
                {
                    var sd = task.GetResultSafely();
                    if (sd != null)
                    {
                        starDifficulty = sd;
                        updateText();
                    }
                }

                return;
            }

            task.ContinueWith(t =>
            {
                Schedule(() =>
                {
                    if (!cancellationToken.IsCancellationRequested && requestId == difficultyRequestId)
                    {
                        var sd = t.GetResultSafely();
                        if (sd != null)
                        {
                            starDifficulty = sd;
                            updateText();
                        }
                    }
                });
            }, CancellationToken.None);
        }

        private void compileTemplate()
        {
            string template = Template.Value ?? string.Empty;
            var tokensList = new List<CompiledToken>();
            var sb = new StringBuilder();

            int i = 0;
            int n = template.Length;

            while (i < n)
            {
                char c = template[i];

                if (c == '{')
                {
                    int j = template.IndexOf('}', i + 1);

                    if (j != -1)
                    {
                        string tokenName = template.Substring(i + 1, j - i - 1);
                        CompiledToken token;
                        bool recognized = false;

                        if (tokenName == "Label")
                        {
                            token = new CompiledToken(TokenKind.Label, Attribute.Value);
                            recognized = true;
                        }
                        else if (tokenName == "Value")
                        {
                            token = new CompiledToken(TokenKind.Value, Attribute.Value);
                            recognized = true;
                        }
                        else if (Enum.TryParse(tokenName, true, out BeatmapAttribute attr)
                                 || tryParseAttributeAlias(tokenName, out attr))
                        {
                            token = new CompiledToken(TokenKind.Attribute, attr);
                            recognized = true;
                        }
                        else
                        {
                            token = default;
                        }

                        if (recognized)
                        {
                            int index = tokensList.IndexOf(token);

                            if (index == -1)
                            {
                                index = tokensList.Count;
                                tokensList.Add(token);
                            }

                            sb.Append('{').Append(index).Append('}');
                            i = j + 1;
                            continue;
                        }

                        sb.Append("{{").Append(tokenName).Append("}}");
                        i = j + 1;
                        continue;
                    }

                    sb.Append("{{");
                    i++;
                    continue;
                }

                if (c == '}')
                {
                    sb.Append("}}");
                    i++;
                    continue;
                }

                sb.Append(c);
                i++;
            }

            compiledFormat = sb.ToString();
            compiledTokens = tokensList.ToArray();
        }

        private void updateText()
        {
            if (compiledTokens.Length == 0)
            {
                text.Text = compiledFormat;
                return;
            }

            var currentBeatmap = beatmap.Value;
            if (currentBeatmap?.BeatmapInfo == null)
            {
                text.Text = string.Empty;
                return;
            }

            var beatmapInfo = currentBeatmap.BeatmapInfo;

            BeatmapDifficulty? difficulty = null;
            double? modRate = null;

            var values = new object?[compiledTokens.Length];

            for (int i = 0; i < compiledTokens.Length; i++)
            {
                var token = compiledTokens[i];

                switch (token.Kind)
                {
                    case TokenKind.Label:
                        values[i] = getLabelString(Attribute.Value);
                        break;

                    case TokenKind.Value:
                        values[i] = getValueString(Attribute.Value, beatmapInfo, ref difficulty, ref modRate);
                        break;

                    case TokenKind.Attribute:
                        values[i] = getValueString(token.Attribute, beatmapInfo, ref difficulty, ref modRate);
                        break;
                }
            }

            text.Text = LocalisableString.Format(compiledFormat, values);
        }

        private LocalisableString getLabelString(BeatmapAttribute attribute)
        {
            switch (attribute)
            {
                case BeatmapAttribute.CircleSize:
                    return BeatmapsetsStrings.ShowStatsCs;

                case BeatmapAttribute.Accuracy:
                    return BeatmapsetsStrings.ShowStatsAccuracy;

                case BeatmapAttribute.HPDrain:
                    return BeatmapsetsStrings.ShowStatsDrain;

                case BeatmapAttribute.ApproachRate:
                    return BeatmapsetsStrings.ShowStatsAr;

                case BeatmapAttribute.StarRating:
                    return BeatmapsetsStrings.ShowStatsStars;

                case BeatmapAttribute.Title:
                    return EditorSetupStrings.Title;

                case BeatmapAttribute.Artist:
                    return EditorSetupStrings.Artist;

                case BeatmapAttribute.DifficultyName:
                    return EditorSetupStrings.DifficultyHeader;

                case BeatmapAttribute.Creator:
                    return EditorSetupStrings.Creator;

                case BeatmapAttribute.Source:
                    return EditorSetupStrings.Source;

                case BeatmapAttribute.Length:
                    return ArtistStrings.TracklistLength.ToTitle();

                case BeatmapAttribute.RankedStatus:
                    return BeatmapDiscussionsStrings.IndexFormBeatmapsetStatusDefault;

                case BeatmapAttribute.BPM:
                    return BeatmapsetsStrings.ShowStatsBpm;

                case BeatmapAttribute.MaxPP:
                    return BeatmapAttributeTextStrings.MaxPP;

                default:
                    return string.Empty;
            }
        }

        private LocalisableString getValueString(BeatmapAttribute attribute, BeatmapInfo beatmapInfo, ref BeatmapDifficulty? difficulty, ref double? modRate)
        {
            switch (attribute)
            {
                case BeatmapAttribute.Title:
                    return new RomanisableString(beatmapInfo.Metadata.TitleUnicode, beatmapInfo.Metadata.Title);

                case BeatmapAttribute.Artist:
                    return new RomanisableString(beatmapInfo.Metadata.ArtistUnicode, beatmapInfo.Metadata.Artist);

                case BeatmapAttribute.DifficultyName:
                    return beatmapInfo.DifficultyName;

                case BeatmapAttribute.Creator:
                    return beatmapInfo.Metadata.Author?.Username ?? string.Empty;

                case BeatmapAttribute.Source:
                    return beatmapInfo.Metadata.Source;

                case BeatmapAttribute.Length:
                    return Math.Round(beatmapInfo.Length / getRate(ref modRate)).ToFormattedDuration();

                case BeatmapAttribute.RankedStatus:
                    return beatmapInfo.Status.GetLocalisableDescription();

                case BeatmapAttribute.BPM:
                    return FormatUtils.RoundBPM(beatmapInfo.BPM, getRate(ref modRate)).ToLocalisableString(@"0.##");

                case BeatmapAttribute.CircleSize:
                    return getDifficulty(beatmapInfo, ref difficulty).CircleSize.ToLocalisableString(@"0.##");

                case BeatmapAttribute.HPDrain:
                    return getDifficulty(beatmapInfo, ref difficulty).DrainRate.ToLocalisableString(@"0.##");

                case BeatmapAttribute.Accuracy:
                    return getDifficulty(beatmapInfo, ref difficulty).OverallDifficulty.ToLocalisableString(@"0.##");

                case BeatmapAttribute.ApproachRate:
                    return getDifficulty(beatmapInfo, ref difficulty).ApproachRate.ToLocalisableString(@"0.##");

                case BeatmapAttribute.StarRating:
                    return (starDifficulty?.Stars ?? difficultyBindable?.Value.Stars ?? 0).FormatStarRating();

                case BeatmapAttribute.MaxPP:
                {
                    var perf = starDifficulty?.PerformanceAttributes ?? difficultyBindable?.Value.PerformanceAttributes;
                    return Math.Round(perf?.Total ?? 0, MidpointRounding.AwayFromZero).ToLocalisableString();
                }

                default:
                    return string.Empty;
            }
        }

        private double getRate(ref double? modRate)
        {
            if (modRate.HasValue)
                return modRate.Value;

            modRate = mods.Value.Count == 0 ? 1.0 : ModUtils.CalculateRateWithMods(mods.Value);
            return modRate.Value;
        }

        private BeatmapDifficulty getDifficulty(BeatmapInfo beatmapInfo, ref BeatmapDifficulty? difficulty)
        {
            if (difficulty != null)
                return difficulty;

            difficulty = cachedRuleset != null
                ? cachedRuleset.GetAdjustedDisplayDifficulty(beatmapInfo, mods.Value)
                : new BeatmapDifficulty(beatmapInfo.Difficulty);

            return difficulty;
        }

        protected override void SetFont(FontUsage font) => text.Font = font.With(size: DEFAULT_TEXT_SIZE);

        protected override void SetTextColour(Colour4 textColour) => text.Colour = textColour;

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            difficultyCancellationSource?.Cancel();
            difficultyCancellationSource?.Dispose();
            difficultyCancellationSource = null;

            difficultyBindable?.UnbindAll();
            difficultyBindable = null;

            modSettingTracker?.Dispose();
            modSettingTracker = null;
        }

        private static bool tryParseAttributeAlias(string tokenName, out BeatmapAttribute attribute)
        {
            if (string.Equals(tokenName, "PP", StringComparison.OrdinalIgnoreCase))
            {
                attribute = BeatmapAttribute.MaxPP;
                return true;
            }

            if (string.Equals(tokenName, "CS", StringComparison.OrdinalIgnoreCase))
            {
                attribute = BeatmapAttribute.CircleSize;
                return true;
            }

            if (string.Equals(tokenName, "AR", StringComparison.OrdinalIgnoreCase))
            {
                attribute = BeatmapAttribute.ApproachRate;
                return true;
            }

            if (string.Equals(tokenName, "OD", StringComparison.OrdinalIgnoreCase))
            {
                attribute = BeatmapAttribute.Accuracy;
                return true;
            }

            if (string.Equals(tokenName, "HP", StringComparison.OrdinalIgnoreCase))
            {
                attribute = BeatmapAttribute.HPDrain;
                return true;
            }

            if (string.Equals(tokenName, "SR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tokenName, "Stars", StringComparison.OrdinalIgnoreCase))
            {
                attribute = BeatmapAttribute.StarRating;
                return true;
            }

            attribute = default;
            return false;
        }

        private readonly record struct CompiledToken(TokenKind Kind, BeatmapAttribute Attribute);

        private enum TokenKind : byte
        {
            Label,
            Value,
            Attribute
        }
    }

    // WARNING: DO NOT ADD ANY VALUES TO THIS ENUM ANYWHERE ELSE THAN AT THE END.
    // Doing so will break existing user skins.
    public enum BeatmapAttribute
    {
        CircleSize,
        HPDrain,
        Accuracy,
        ApproachRate,
        StarRating,
        Title,
        Artist,
        DifficultyName,
        Creator,
        Length,
        RankedStatus,
        BPM,
        Source,
        MaxPP
    }
}
