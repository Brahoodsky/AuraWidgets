using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace AuraWidgets
{
    public class ThemePalette
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public Brush CardBackground { get; set; }
        public Brush CardBorder { get; set; }
        public Brush SubCardBackground { get; set; }
        public Brush SubCardBorder { get; set; }
        public Brush InputBackground { get; set; }
        public Brush ButtonBackground { get; set; }
        public Brush ButtonHover { get; set; }
        public Brush AccentBrush { get; set; }
        public Brush AccentHover { get; set; }
        public Brush AccentSoft { get; set; }
        public Brush SuccessBrush { get; set; }
        public Brush WarningBrush { get; set; }
        public Brush DangerBrush { get; set; }
        public Brush RainBrush { get; set; }
        public Brush RainSoftBrush { get; set; }
        public Brush TextPrimary { get; set; }
        public Brush TextSecondary { get; set; }
        public Brush TextMuted { get; set; }
        public Brush TextOnAccent { get; set; }
        public Brush RingTrack { get; set; }
        public Brush DividerBrush { get; set; }
        public Color ShadowColor { get; set; }
        public double ShadowOpacity { get; set; }
    }

    public static class ThemeManager
    {
        private static readonly Dictionary<string, ThemePalette> Palettes = new Dictionary<string, ThemePalette>(StringComparer.OrdinalIgnoreCase);

        static ThemeManager()
        {
            Palettes["LightFrosted"] = BuildLightFrosted();
            Palettes["DarkGlass"] = BuildDarkGlass();
            Palettes["MinimalClear"] = BuildMinimalClear();
            Palettes["MidnightNeon"] = BuildMidnightNeon();
        }

        public static ThemePalette GetPalette(string key)
        {
            if (!string.IsNullOrEmpty(key) && Palettes.ContainsKey(key))
            {
                return Palettes[key];
            }
            return Palettes["LightFrosted"];
        }

        public static string[] GetThemeKeys()
        {
            return new string[] { "LightFrosted", "DarkGlass", "MinimalClear", "MidnightNeon" };
        }

        private static Color FromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush Solid(string hex)
        {
            SolidColorBrush b = new SolidColorBrush(FromHex(hex));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush Gradient(string hexTopLeft, string hexBottomRight)
        {
            LinearGradientBrush g = new LinearGradientBrush(
                FromHex(hexTopLeft),
                FromHex(hexBottomRight),
                new Point(0, 0),
                new Point(1, 1));
            g.Freeze();
            return g;
        }

        private static ThemePalette BuildLightFrosted()
        {
            ThemePalette p = new ThemePalette();
            p.Key = "LightFrosted";
            p.DisplayName = "Açık Buzlu Cam";
            p.CardBackground = Gradient("#E4F8FBFF", "#CFEAF2FC");
            p.CardBorder = Solid("#EEFFFFFF");
            p.SubCardBackground = Solid("#7FFFFFFF");
            p.SubCardBorder = Solid("#CCFFFFFF");
            p.InputBackground = Solid("#B8FFFFFF");
            p.ButtonBackground = Solid("#9EFFFFFF");
            p.ButtonHover = Solid("#E8FFFFFF");
            p.AccentBrush = Solid("#2563EB");
            p.AccentHover = Solid("#1D4ED8");
            p.AccentSoft = Solid("#202563EB");
            p.SuccessBrush = Solid("#059669");
            p.WarningBrush = Solid("#D97706");
            p.DangerBrush = Solid("#DC2626");
            p.RainBrush = Solid("#0284C7");
            p.RainSoftBrush = Solid("#1E0284C7");
            p.TextPrimary = Solid("#141C2B");
            p.TextSecondary = Solid("#475569");
            p.TextMuted = Solid("#64748B");
            p.TextOnAccent = Solid("#FFFFFF");
            p.RingTrack = Solid("#241E293B");
            p.DividerBrush = Solid("#1E0F172A");
            p.ShadowColor = FromHex("#16233E");
            p.ShadowOpacity = 0.16;
            return p;
        }

        private static ThemePalette BuildDarkGlass()
        {
            ThemePalette p = new ThemePalette();
            p.Key = "DarkGlass";
            p.DisplayName = "Koyu Cam";
            p.CardBackground = Gradient("#D4141D2E", "#C40D1422");
            p.CardBorder = Solid("#33FFFFFF");
            p.SubCardBackground = Solid("#1CFFFFFF");
            p.SubCardBorder = Solid("#26FFFFFF");
            p.InputBackground = Solid("#24FFFFFF");
            p.ButtonBackground = Solid("#22FFFFFF");
            p.ButtonHover = Solid("#38FFFFFF");
            p.AccentBrush = Solid("#3B82F6");
            p.AccentHover = Solid("#60A5FA");
            p.AccentSoft = Solid("#2E3B82F6");
            p.SuccessBrush = Solid("#10B981");
            p.WarningBrush = Solid("#F59E0B");
            p.DangerBrush = Solid("#EF4444");
            p.RainBrush = Solid("#38BDF8");
            p.RainSoftBrush = Solid("#2838BDF8");
            p.TextPrimary = Solid("#F8FAFC");
            p.TextSecondary = Solid("#CBD5E1");
            p.TextMuted = Solid("#94A3B8");
            p.TextOnAccent = Solid("#FFFFFF");
            p.RingTrack = Solid("#28FFFFFF");
            p.DividerBrush = Solid("#22FFFFFF");
            p.ShadowColor = FromHex("#000000");
            p.ShadowOpacity = 0.36;
            return p;
        }

        private static ThemePalette BuildMinimalClear()
        {
            ThemePalette p = new ThemePalette();
            p.Key = "MinimalClear";
            p.DisplayName = "Minimal Şeffaf";
            p.CardBackground = Gradient("#92FFFFFF", "#6EEEF4FF");
            p.CardBorder = Solid("#A6FFFFFF");
            p.SubCardBackground = Solid("#59FFFFFF");
            p.SubCardBorder = Solid("#8CFFFFFF");
            p.InputBackground = Solid("#8CFFFFFF");
            p.ButtonBackground = Solid("#7AFFFFFF");
            p.ButtonHover = Solid("#C8FFFFFF");
            p.AccentBrush = Solid("#2563EB");
            p.AccentHover = Solid("#1D4ED8");
            p.AccentSoft = Solid("#242563EB");
            p.SuccessBrush = Solid("#059669");
            p.WarningBrush = Solid("#D97706");
            p.DangerBrush = Solid("#DC2626");
            p.RainBrush = Solid("#0284C7");
            p.RainSoftBrush = Solid("#1E0284C7");
            p.TextPrimary = Solid("#0F172A");
            p.TextSecondary = Solid("#334155");
            p.TextMuted = Solid("#475569");
            p.TextOnAccent = Solid("#FFFFFF");
            p.RingTrack = Solid("#260F172A");
            p.DividerBrush = Solid("#1C0F172A");
            p.ShadowColor = FromHex("#0F172A");
            p.ShadowOpacity = 0.12;
            return p;
        }

        private static ThemePalette BuildMidnightNeon()
        {
            ThemePalette p = new ThemePalette();
            p.Key = "MidnightNeon";
            p.DisplayName = "Gece Neon";
            p.CardBackground = Gradient("#DC0D1226", "#CA1A1238");
            p.CardBorder = Solid("#788B5CF6");
            p.SubCardBackground = Solid("#1F8B5CF6");
            p.SubCardBorder = Solid("#3D22D3EE");
            p.InputBackground = Solid("#261E1B4B");
            p.ButtonBackground = Solid("#268B5CF6");
            p.ButtonHover = Solid("#448B5CF6");
            p.AccentBrush = Solid("#8B5CF6");
            p.AccentHover = Solid("#A78BFA");
            p.AccentSoft = Solid("#3322D3EE");
            p.SuccessBrush = Solid("#34D399");
            p.WarningBrush = Solid("#FBBF24");
            p.DangerBrush = Solid("#FB7185");
            p.RainBrush = Solid("#38BDF8");
            p.RainSoftBrush = Solid("#2838BDF8");
            p.TextPrimary = Solid("#F1F5F9");
            p.TextSecondary = Solid("#C4B5FD");
            p.TextMuted = Solid("#94A3B8");
            p.TextOnAccent = Solid("#FFFFFF");
            p.RingTrack = Solid("#2CE2E8F0");
            p.DividerBrush = Solid("#338B5CF6");
            p.ShadowColor = FromHex("#090418");
            p.ShadowOpacity = 0.45;
            return p;
        }

        public static Color ExtractDominantAccentFromImage(byte[] imageBytes)
        {
            Color spotifyGreen = Color.FromRgb(29, 185, 84);
            if (imageBytes == null || imageBytes.Length == 0) return spotifyGreen;

            try
            {
                using (MemoryStream ms = new MemoryStream(imageBytes))
                using (System.Drawing.Image src = System.Drawing.Image.FromStream(ms))
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(24, 24))
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.DrawImage(src, 0, 0, 24, 24);

                    double bestScore = -1.0;
                    int bestR = spotifyGreen.R;
                    int bestG = spotifyGreen.G;
                    int bestB = spotifyGreen.B;

                    for (int y = 0; y < 24; y++)
                    {
                        for (int x = 0; x < 24; x++)
                        {
                            System.Drawing.Color px = bmp.GetPixel(x, y);
                            int r = px.R;
                            int gr = px.G;
                            int b = px.B;
                            int max = Math.Max(r, Math.Max(gr, b));
                            int min = Math.Min(r, Math.Min(gr, b));
                            double lum = (0.299 * r + 0.587 * gr + 0.114 * b) / 255.0;
                            if (lum < 0.14 || lum > 0.90 || max == 0) continue;

                            double sat = (max - min) / (double)max;
                            if (sat < 0.22) continue;

                            double score = sat * sat * (1.0 - Math.Abs(lum - 0.52));
                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestR = r;
                                bestG = gr;
                                bestB = b;
                            }
                        }
                    }

                    if (bestScore > 0)
                    {
                        int maxCh = Math.Max(bestR, Math.Max(bestG, bestB));
                        if (maxCh > 0 && maxCh < 195)
                        {
                            double boost = 205.0 / maxCh;
                            bestR = Math.Min(255, (int)Math.Round(bestR * boost));
                            bestG = Math.Min(255, (int)Math.Round(bestG * boost));
                            bestB = Math.Min(255, (int)Math.Round(bestB * boost));
                        }
                        return Color.FromRgb((byte)bestR, (byte)bestG, (byte)bestB);
                    }
                }
            }
            catch
            {
            }

            return spotifyGreen;
        }

        public static ThemePalette BuildSpotifyDynamicPalette(Color accent)
        {
            Color baseTop = Color.FromRgb(16, 20, 25);
            Color baseBot = Color.FromRgb(11, 14, 18);

            Color top = Blend(baseTop, accent, 0.22, 232);
            Color bot = Blend(baseBot, accent, 0.09, 222);

            LinearGradientBrush bg = new LinearGradientBrush(top, bot, new Point(0, 0), new Point(1, 1));
            bg.Freeze();

            SolidColorBrush border = new SolidColorBrush(Color.FromArgb(145, accent.R, accent.G, accent.B));
            border.Freeze();

            SolidColorBrush accentBrush = new SolidColorBrush(accent);
            accentBrush.Freeze();

            Color hoverCol = Color.FromRgb(
                (byte)Math.Min(255, accent.R + 24),
                (byte)Math.Min(255, accent.G + 24),
                (byte)Math.Min(255, accent.B + 24));
            SolidColorBrush accentHover = new SolidColorBrush(hoverCol);
            accentHover.Freeze();

            SolidColorBrush accentSoft = new SolidColorBrush(Color.FromArgb(52, accent.R, accent.G, accent.B));
            accentSoft.Freeze();

            double accentLum = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255.0;
            SolidColorBrush textOnAccent = new SolidColorBrush(accentLum > 0.68 ? Color.FromRgb(11, 17, 23) : Colors.White);
            textOnAccent.Freeze();

            ThemePalette p = new ThemePalette();
            p.Key = "SpotifyDynamic";
            p.DisplayName = "Spotify Dinamik";
            p.CardBackground = bg;
            p.CardBorder = border;
            p.SubCardBackground = Solid("#1EFFFFFF");
            p.SubCardBorder = Solid("#2CFFFFFF");
            p.InputBackground = Solid("#26FFFFFF");
            p.ButtonBackground = Solid("#24FFFFFF");
            p.ButtonHover = Solid("#3CFFFFFF");
            p.AccentBrush = accentBrush;
            p.AccentHover = accentHover;
            p.AccentSoft = accentSoft;
            p.SuccessBrush = Solid("#1DB954");
            p.WarningBrush = Solid("#F59E0B");
            p.DangerBrush = Solid("#EF4444");
            p.RainBrush = Solid("#38BDF8");
            p.RainSoftBrush = Solid("#2838BDF8");
            p.TextPrimary = Solid("#F8FAFC");
            p.TextSecondary = Solid("#CBD5E1");
            p.TextMuted = Solid("#94A3B8");
            p.TextOnAccent = textOnAccent;
            p.RingTrack = Solid("#2EFFFFFF");
            p.DividerBrush = Solid("#26FFFFFF");
            p.ShadowColor = accent;
            p.ShadowOpacity = 0.34;
            return p;
        }

        private static Color Blend(Color baseCol, Color tint, double ratio, byte alpha)
        {
            byte r = (byte)Math.Round(baseCol.R * (1.0 - ratio) + tint.R * ratio);
            byte g = (byte)Math.Round(baseCol.G * (1.0 - ratio) + tint.G * ratio);
            byte b = (byte)Math.Round(baseCol.B * (1.0 - ratio) + tint.B * ratio);
            return Color.FromArgb(alpha, r, g, b);
        }
    }
}
