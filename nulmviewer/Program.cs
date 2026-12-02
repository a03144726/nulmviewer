namespace nulmviewer
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();
            // nulmviewer.exe --dumptex <in.nutexb> <out.png> [layer]
            if (args.Length >= 3 && args[0] == "--dumptex")
            {
                var t = Lumen.Nutexb.Load(args[1]);
                int layer = args.Length >= 4 ? int.Parse(args[3]) : 0;
                SaveBgraPng(t.Layers[layer], t.Width, t.Height, args[2]);
                return;
            }
            Application.Run(new Form1(args));
        }

        internal static void SaveBgraPng(byte[] bgra, int w, int h, string path)
        {
            using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
            for (int y = 0; y < h; y++)
                System.Runtime.InteropServices.Marshal.Copy(bgra, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
            bmp.UnlockBits(data);
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
