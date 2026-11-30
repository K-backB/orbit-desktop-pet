using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class GenerateArtwork
{
    private const int FrameWidth = 192, FrameHeight = 208;
    private static readonly string[] Themes = { "aurora", "sunset", "orchid", "midnight" };
    private static readonly string[] Actions = { "eat", "stretch", "charge", "kick", "stomp" };
    private static readonly string[,] Colors = {
        { "#73DFC9", "#249DA0", "#F4D474" },
        { "#FFAD84", "#D65763", "#FFE27B" },
        { "#CFB1F8", "#8866D1", "#FFAAD7" },
        { "#86AFF0", "#4F6AC2", "#90F2FD" }
    };
    private static readonly int[] FrameCounts = { 6, 8, 8, 4, 5, 8, 6, 6, 6, 8, 8 };
    private static readonly Color Ink = ColorFrom("#22314C");

    private static void Main(string[] args)
    {
        string assets = args[0];
        for (int theme = 0; theme < Themes.Length; theme++)
        {
            string folder = theme == 0 ? assets : Path.Combine(assets, "wardrobe", Themes[theme]);
            Directory.CreateDirectory(folder);
            using (var atlas = new Bitmap(FrameWidth * 8, FrameHeight * FrameCounts.Length))
            using (var canvas = Graphics.FromImage(atlas))
            {
                for (int row = 0; row < FrameCounts.Length; row++)
                    for (int frame = 0; frame < FrameCounts[row]; frame++)
                        using (var image = DrawFrame(theme, row, frame))
                            canvas.DrawImageUnscaled(image, frame * FrameWidth, row * FrameHeight);
                atlas.Save(Path.Combine(folder, "pet.png"), ImageFormat.Png);
            }
            using (var image = DrawFrame(theme, 0, 0))
            {
                if (theme == 0) WriteIcon(image, Path.Combine(assets, "pet.ico"));
                else image.Save(Path.Combine(folder, "preview.png"), ImageFormat.Png);
            }
            for (int action = 0; action < Actions.Length; action++)
            {
                string actionFolder = Path.Combine(folder, Actions[action]);
                Directory.CreateDirectory(actionFolder);
                for (int frame = 0; frame < 6; frame++)
                    using (var image = DrawFrame(theme, 11 + action, frame))
                        image.Save(Path.Combine(actionFolder, frame.ToString("00") + ".png"), ImageFormat.Png);
            }
        }
    }

    private static Bitmap DrawFrame(int theme, int row, int frame)
    {
        var image = new Bitmap(FrameWidth, FrameHeight);
        Color shell = ColorFrom(Colors[theme, 0]);
        Color shade = ColorFrom(Colors[theme, 1]);
        Color light = ColorFrom(Colors[theme, 2]);
        float wave = (float)Math.Sin(frame * Math.PI / 4);
        float motion = (float)Math.Sin(frame * Math.PI / (FrameCounts[Math.Min(row, 8)] - 1));
        bool walking = row == 1 || row == 2 || row == 5;
        float lift = walking ? 7 * Math.Abs(wave) : 3 * motion;
        if (row == 3 || row == 15) lift = new[] { 0, 8, 26, 0, 0, 0 }[frame];
        if (row == 8) lift = -7;
        if (row == 14) lift = 3;
        int look = row == 1 ? 8 : row == 2 ? -8 : row >= 9 && row <= 10 ? (row == 9 ? frame - 4 : 4 - frame) * 3 : 0;
        using (var g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            FillEllipse(g, Color.FromArgb(44, Ink), 46 + lift / 2, 184, 100 - lift, 13);
            g.TranslateTransform(0, -lift);
            float step = walking ? wave * 16 : 0;
            Leg(g, shell, shade, 70, 171 + step / 3, 55 + step);
            if (row == 14 && frame >= 1 && frame <= 3)
            {
                Line(g, Ink, 15, 116, 156, 156 + (frame == 2 ? 9 : 0), 142);
                Line(g, shell, 9, 116, 156, 156 + (frame == 2 ? 9 : 0), 142);
                FillEllipse(g, light, 144 + (frame == 2 ? 9 : 0), 130, 24, 18);
            }
            else Leg(g, shell, shade, 122, 171 - step / 3, 106 - step);

            float handY = row == 4 ? 143 - 23 * Math.Abs(wave) : 151;
            float handX = row == 12 ? 141 + new[] { 0, 13, 31, 19, 8, 0 }[frame] : 141;
            Arm(g, shade, 57, 137, 46, 157);
            Arm(g, shade, 133, 137, handX, handY);

            RoundRect(g, 59, 115, 74, 57, 19, shade, Ink, 4);
            RoundRect(g, 76, 140, 40, 19, 6, Ink, Ink, 1);
            for (int indicator = 0; indicator < 3; indicator++)
                FillEllipse(g, row == 13 && indicator > frame % 3 ? shade : light, 83 + 10 * indicator, 147, 6, 5);

            Line(g, Ink, 5, 94, 61, 103, 38);
            RoundRect(g, 95, 27, 17, 16, 6, light, Ink, 3);
            RoundRect(g, 40, 58, 112, 80, 24, shell, Ink, 4);
            RoundRect(g, 53, 73, 86, 45, 13, Ink, Ink, 2);
            Line(g, Color.FromArgb(170, Color.White), 2, 62, 65, 82, 65);
            for (int eye = 0; eye < 2; eye++)
            {
                int x = 71 + 34 * eye + look;
                if (row == 8 || row == 0 && frame == 2)
                    Line(g, light, 2, x, 94, x + 11, 94);
                else
                {
                    RoundRect(g, x, 86, 10, row == 7 ? 9 : 15, 4, light, light, 1);
                    FillEllipse(g, Color.White, x + 2, 88, 3, 3);
                }
            }
            Line(g, shade, 3, 88, 127, 105, 127);

            if (row == 11 && frame <= 4)
            {
                int snackY = 145 - Math.Min(frame, 3) * 9;
                RoundRect(g, 145, snackY, 22, 29, 4, light, Ink, 2);
                RoundRect(g, 152, snackY - 4, 8, 6, 2, light, Ink, 2);
                Line(g, Ink, 2, 151, snackY + 14, 161, snackY + 14);
                Line(g, Ink, 2, 156, snackY + 9, 156, snackY + 19);
            }
            if ((row == 6 || row == 13 || row >= 14) && frame >= 1 && frame <= 4)
            {
                Spark(g, light, 154 + frame * 4, row >= 14 ? 120 + frame * 9 : 67 - frame * 2, 8);
                Spark(g, light, 37 - frame * 2, 83 + frame * 4, 5);
            }
        }
        return image;
    }

    private static void Leg(Graphics g, Color shell, Color shade, float x, float y, float footX)
    {
        Line(g, Ink, 12, x, 160, x, y + 10);
        Line(g, shade, 6, x, 160, x, y + 10);
        RoundRect(g, footX, y + 6, 30, 15, 6, shell, Ink, 3);
    }

    private static void Arm(Graphics g, Color shade, float x, float y, float handX, float handY)
    {
        Line(g, Ink, 13, x, y, handX, handY);
        Line(g, shade, 8, x, y, handX, handY);
        RoundRect(g, handX - 8, handY - 7, 16, 15, 6, shade, Ink, 3);
    }

    private static void Spark(Graphics g, Color color, int x, int y, int radius)
    {
        Line(g, color, 2, x - radius, y, x + radius, y);
        Line(g, color, 2, x, y - radius, x, y + radius);
    }

    private static Color ColorFrom(string hex) { return ColorTranslator.FromHtml(hex); }

    private static void FillEllipse(Graphics g, Color color, float x, float y, float w, float h)
    {
        using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x, y, w, h);
    }

    private static void Line(Graphics g, Color color, float width, float x, float y, float x2, float y2)
    {
        using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(pen, x, y, x2, y2);
    }

    private static void RoundRect(Graphics g, float x, float y, float w, float h, int radius, Color fill, Color edge, int weight)
    {
        using (var outline = new GraphicsPath())
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(edge, weight))
        {
            int diameter = radius * 2;
            outline.AddArc(x, y, diameter, diameter, 180, 90);
            outline.AddArc(x + w - diameter, y, diameter, diameter, 270, 90);
            outline.AddArc(x + w - diameter, y + h - diameter, diameter, diameter, 0, 90);
            outline.AddArc(x, y + h - diameter, diameter, diameter, 90, 90);
            outline.CloseFigure();
            g.FillPath(brush, outline);
            g.DrawPath(pen, outline);
        }
    }

    private static void WriteIcon(Bitmap image, string path)
    {
        using (var icon = new Bitmap(48, 48))
        using (var graphics = Graphics.FromImage(icon))
        using (var png = new MemoryStream())
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, new Rectangle(0, 0, 48, 48), new Rectangle(18, 22, 154, 174), GraphicsUnit.Pixel);
            icon.Save(png, ImageFormat.Png);
            // ICO directory with one 48-pixel PNG entry.
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write((byte)48);
            writer.Write((byte)48);
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write((int)png.Length);
            writer.Write(22);
            writer.Write(png.ToArray());
        }
    }
}
