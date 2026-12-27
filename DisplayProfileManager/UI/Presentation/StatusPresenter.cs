using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace DisplayProfileManager.UI.Presentation
{
    internal sealed record StatusText(string Start, string Outcome)
    {
        public string Full => string.IsNullOrEmpty(Outcome) ? Start : Start + StatusPresenter.Separator + Outcome;
    }

    internal sealed class StatusPresenter
    {
        internal const string Separator = " — ";

        private readonly TextBlock _block;
        private IReadOnlyList<StatusText> _variants = [];
        private bool _keepEnd;

        public StatusPresenter(TextBlock block)
        {
            _block = block ?? throw new ArgumentNullException(nameof(block));
            _block.TextWrapping = TextWrapping.NoWrap;
            _block.TextTrimming = TextTrimming.CharacterEllipsis;
            _block.SizeChanged += (_, _) => Fit();
        }

        public Inline CurrentInline => _block.Inlines.FirstInline;

        public void Show(string text) => Show([new StatusText(text ?? string.Empty, null)], keepEnd: false);

        public void Show(IReadOnlyList<StatusText> variants) => Show(variants, keepEnd: true);

        private void Show(IReadOnlyList<StatusText> variants, bool keepEnd)
        {
            if (variants == null || variants.Count == 0) throw new ArgumentException("At least one status variant is required", nameof(variants));

            _variants = variants;
            _keepEnd = keepEnd;
            _block.Text = variants[0].Full;
            Fit();
        }

        public void ShowInline(Inline inline)
        {
            _variants = [];
            _block.Inlines.Clear();
            _block.Inlines.Add(inline);
            _block.ToolTip = null;
        }

        private void Fit()
        {
            if (_variants.Count == 0) return;

            double available = _block.ActualWidth;
            if (available <= 0) return;

            if (_keepEnd)
                _block.Text = FitKeepingEnd(_variants, available, Measure);

            string full = _variants[0].Full;
            _block.ToolTip = Measure(full) > available ? full : null;
        }

        internal static string FitKeepingEnd(IReadOnlyList<StatusText> variants, double availableWidth, Func<string, double> measure)
        {
            StatusText fitting = variants.FirstOrDefault(v => measure(v.Full) <= availableWidth);
            if (fitting != null)
            {
                return fitting.Full;
            }

            StatusText shortest = variants[^1];
            if (string.IsNullOrEmpty(shortest.Outcome))
            {
                return shortest.Full;
            }

            string head = shortest.Start;
            string outcome = Separator + shortest.Outcome;
            for (int keep = head.Length - 1; keep > 0; keep--)
            {
                string candidate = head[..keep].TrimEnd() + "…" + outcome;
                if (measure(candidate) <= availableWidth)
                {
                    return candidate;
                }
            }

            return "…" + outcome;
        }

        private double Measure(string text)
        {
            var typeface = new Typeface(_block.FontFamily, _block.FontStyle, _block.FontWeight, _block.FontStretch);
            var formatted = new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                _block.FlowDirection,
                typeface,
                _block.FontSize,
                Brushes.Black,
                VisualTreeHelper.GetDpi(_block).PixelsPerDip);
            return formatted.WidthIncludingTrailingWhitespace;
        }
    }
}
