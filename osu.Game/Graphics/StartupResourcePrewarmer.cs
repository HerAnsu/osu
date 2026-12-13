// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Audio.Sample;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;

namespace osu.Game.Graphics
{
    /// <summary>
    /// Pre-warms common UI audio samples and font glyphs on a background thread after startup
    /// so opening dialogs, notifications, debug overlays, or panels never blocks the update thread.
    /// </summary>
    internal static class StartupResourcePrewarmer
    {
        private static readonly string[] ui_samples =
        {
            @"UI/notification-default",
            @"UI/notification-done",
            @"UI/notification-error",
            @"UI/notification-cancel",
            @"UI/notification-mention",
            @"UI/notification-friend-online",
            @"UI/notification-friend-offline",
            @"UI/dialog-pop-in",
            @"UI/dialog-pop-out",
            @"UI/dialog-ok-hover",
            @"UI/dialog-ok-select",
            @"UI/dialog-ok-select-disabled",
            @"UI/dialog-cancel-hover",
            @"UI/dialog-cancel-select",
            @"UI/dialog-cancel-select-disabled",
            @"UI/dialog-dangerous-tick",
            @"UI/dialog-dangerous-select",
            @"UI/default-hover",
            @"UI/default-select",
            @"UI/default-select-disabled",
            @"UI/button-hover",
            @"UI/button-select",
            @"UI/button-select-disabled",
            @"UI/button-sidebar-hover",
            @"UI/button-sidebar-select",
            @"UI/button-sidebar-select-disabled",
            @"UI/tabselect-hover",
            @"UI/tabselect-select",
            @"UI/menu-open-hover",
            @"UI/menu-open-select",
        };

        private static readonly string[] ui_textures =
        {
            @"Icons/hare",
            @"Icons/tortoise",
            @"Icons/BeatmapDetails/mod-icon",
            @"Icons/BeatmapDetails/mod-icon-extender",
        };

        private static readonly string[] roboto_fonts =
        {
            @"Roboto-Regular",
            @"Roboto-Bold",
            @"RobotoCondensed-Regular",
        };

        private static readonly string[] ascii_ui_fonts =
        {
            @"Torus-Regular",
            @"Torus-Light",
            @"Torus-SemiBold",
            @"Torus-Bold",
            @"Torus-Alternate-Regular",
            @"Torus-Alternate-Bold",
            @"Inter-Regular",
            @"Inter-SemiBold",
            @"Inter-Bold",
        };

        private static readonly string[] cyrillic_ui_fonts =
        {
            @"Inter-Regular",
            @"Inter-SemiBold",
            @"Inter-Bold",
            @"Torus-Regular",
            @"Torus-SemiBold",
            @"Torus-Bold",
            @"Torus-Alternate-Bold",
        };

        private static readonly string[] symbol_fonts =
        {
            @"Torus-Regular",
            @"Torus-SemiBold",
            @"Torus-Bold",
            @"Torus-Alternate-Bold",
            @"Inter-Regular",
            @"Noto-Basic",
        };

        private static readonly string[] venera_fonts =
        {
            @"Venera-Bold",
        };

        private static readonly IconUsage[] song_select_icons =
        {
            FontAwesome.Solid.ChevronRight,
            FontAwesome.Solid.ChevronDown,
            FontAwesome.Solid.Eye,
            FontAwesome.Solid.SyncAlt,
            FontAwesome.Solid.Star,
            FontAwesome.Solid.Heart,
            FontAwesome.Regular.Heart,
            FontAwesome.Solid.Times,
            FontAwesome.Solid.ExchangeAlt,
            FontAwesome.Solid.Random,
            FontAwesome.Solid.Cog,
            FontAwesome.Solid.Circle,
            FontAwesome.Regular.QuestionCircle,
            FontAwesome.Solid.SortUp,
            FontAwesome.Solid.SortDown,
            FontAwesome.Solid.PencilAlt,
            FontAwesome.Solid.Check,
            FontAwesome.Solid.Search,
            FontAwesome.Solid.Book,
            FontAwesome.Solid.Trash,
            FontAwesome.Solid.Eraser,
            FontAwesome.Solid.Unlink,
        };

        private const string roboto_chars = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz.,:;-_/+*%()[]!?@#";
        private const string venera_chars = "0123456789.,%+-: ";
        private const string extra_cyrillic_chars = "Ёё№…–—";
        private const string common_symbol_chars = "★∞×♪•–—…№→←«»";
        private const string japanese_symbol_chars = "ー〜「」『』・！？";

        private const int glyph_batch_size = 8;
        private const int batch_delay_ms = 20;

        public static Task PrewarmAsync(ISampleStore? samples, FontStore? fonts, CancellationToken cancellationToken, TextureStore? textures = null)
        {
            if (cancellationToken.IsCancellationRequested)
                return Task.CompletedTask;

            return Task.Run(async () =>
            {
                try
                {
                    if (samples != null)
                        prewarmSamples(samples, cancellationToken);

                    if (textures != null)
                        prewarmTextures(textures, cancellationToken);

                    if (fonts != null)
                        await prewarmFontsAsync(fonts, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"{nameof(StartupResourcePrewarmer)} failed");
                }
            });
        }

        private static void prewarmTextures(TextureStore textures, CancellationToken cancellationToken)
        {
            for (int i = 0; i < ui_textures.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    textures.Get(ui_textures[i]);
                }
                catch
                {
                    // Ignore missing optional texture assets (e.g. headless test stores).
                }
            }
        }

        private static void prewarmSamples(ISampleStore samples, CancellationToken cancellationToken)
        {
            for (int i = 0; i < ui_samples.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    samples.Get(ui_samples[i]);
                }
                catch
                {
                    // Ignore missing optional sample variants (e.g. headless test stores).
                }
            }
        }

        private static async Task prewarmFontsAsync(FontStore fonts, CancellationToken cancellationToken)
        {
            int fetchedInBatch = 0;

            for (int i = 0; i < roboto_fonts.Length; i++)
                fetchedInBatch = await prewarmFontCharsAsync(fonts, roboto_fonts[i], roboto_chars, fetchedInBatch, cancellationToken).ConfigureAwait(false);

            for (int i = 0; i < ascii_ui_fonts.Length; i++)
                fetchedInBatch = await prewarmFontRangeAsync(fonts, ascii_ui_fonts[i], ' ', '~', fetchedInBatch, cancellationToken).ConfigureAwait(false);

            for (int i = 0; i < cyrillic_ui_fonts.Length; i++)
            {
                string fontName = cyrillic_ui_fonts[i];
                fetchedInBatch = await prewarmFontRangeAsync(fonts, fontName, '\u0410', '\u044F', fetchedInBatch, cancellationToken).ConfigureAwait(false);
                fetchedInBatch = await prewarmFontCharsAsync(fonts, fontName, extra_cyrillic_chars, fetchedInBatch, cancellationToken).ConfigureAwait(false);
            }

            for (int i = 0; i < venera_fonts.Length; i++)
                fetchedInBatch = await prewarmFontCharsAsync(fonts, venera_fonts[i], venera_chars, fetchedInBatch, cancellationToken).ConfigureAwait(false);

            for (int i = 0; i < symbol_fonts.Length; i++)
                fetchedInBatch = await prewarmFontCharsAsync(fonts, symbol_fonts[i], common_symbol_chars, fetchedInBatch, cancellationToken).ConfigureAwait(false);

            fetchedInBatch = await prewarmIconsAsync(fonts, song_select_icons, fetchedInBatch, cancellationToken).ConfigureAwait(false);

            // Warm common Japanese kana & punctuation last so CJK scrolling starts with cached atlases without slowing startup UI.
            fetchedInBatch = await prewarmFontRangeAsync(fonts, @"Noto-CJK-Basic", '\u3041', '\u3096', fetchedInBatch, cancellationToken).ConfigureAwait(false);
            fetchedInBatch = await prewarmFontRangeAsync(fonts, @"Noto-CJK-Basic", '\u30A1', '\u30F6', fetchedInBatch, cancellationToken).ConfigureAwait(false);
            await prewarmFontCharsAsync(fonts, @"Noto-CJK-Basic", japanese_symbol_chars, fetchedInBatch, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> prewarmIconsAsync(FontStore fonts, IconUsage[] icons, int fetchedInBatch, CancellationToken cancellationToken)
        {
            for (int i = 0; i < icons.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                tryGetGlyph(fonts, icons[i].FontName, icons[i].Icon);

                if (++fetchedInBatch >= glyph_batch_size)
                {
                    fetchedInBatch = 0;
                    await Task.Delay(batch_delay_ms, cancellationToken).ConfigureAwait(false);
                }
            }

            return fetchedInBatch;
        }

        private static async Task<int> prewarmFontRangeAsync(FontStore fonts, string fontName, char start, char end, int fetchedInBatch, CancellationToken cancellationToken)
        {
            for (char c = start; c <= end; c++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                tryGetGlyph(fonts, fontName, c);

                if (++fetchedInBatch >= glyph_batch_size)
                {
                    fetchedInBatch = 0;
                    await Task.Delay(batch_delay_ms, cancellationToken).ConfigureAwait(false);
                }
            }

            return fetchedInBatch;
        }

        private static async Task<int> prewarmFontCharsAsync(FontStore fonts, string fontName, string chars, int fetchedInBatch, CancellationToken cancellationToken)
        {
            for (int i = 0; i < chars.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                tryGetGlyph(fonts, fontName, chars[i]);

                if (++fetchedInBatch >= glyph_batch_size)
                {
                    fetchedInBatch = 0;
                    await Task.Delay(batch_delay_ms, cancellationToken).ConfigureAwait(false);
                }
            }

            return fetchedInBatch;
        }

        private static void tryGetGlyph(FontStore fonts, string fontName, char character)
        {
            try
            {
                fonts.Get(fontName, character);
            }
            catch
            {
                // Ignore glyph lookup failures in headless test environments.
            }
        }
    }
}
