using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

static class StartPreview
{
    [STAThread]
    static void Main()
    {
        try
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            var program = new ProcessStartInfo(Path.Combine(root, "Flux.exe"), "--preview");
            program.WorkingDirectory = root;
            program.UseShellExecute = false;
            using (Process process = Process.Start(program)) {}
        }
        catch (Exception e)
        {
            MessageBox.Show("请先将整个压缩包解压到同一目录。\n" + e.Message,
                "Flux 只读预览", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
