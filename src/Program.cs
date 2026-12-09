using System;
using System.Windows.Forms;

namespace MemoryGuard
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            // 必须在任何窗口创建前声明 DPI 感知，否则高缩放比下全屏判定会失准
            try { Native.SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Application.ThreadException += delegate (object s, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(e.Exception.Message, "MemoryGuard 出错",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            Application.Run(new MainForm());
        }
    }
}
