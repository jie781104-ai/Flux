using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Flux {
class Board {
    public string Name="";
    public int Thermal=-1;
    public double Watt=-1,Max=-1,Cap=-1,Temp=-1,Clock=-1,Used=-1;
    static double Num(XElement element,string key){
        if(element==null||element.Element(key)==null)return -1;
        double value;
        return double.TryParse(element.Element(key).Value.Trim().Split(' ')[0],NumberStyles.Float,CultureInfo.InvariantCulture,out value)?value:-1;
    }
    public static Board Read(){
        var r=new Board();
        try {
            string tool=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
            if(!File.Exists(tool))tool=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA Corporation\NVSMI\nvidia-smi.exe");
            if(!File.Exists(tool))return r;
            using(var p=Process.Start(new ProcessStartInfo(tool,"-q -x"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,WorkingDirectory=Environment.SystemDirectory})){
                var task=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(3500)){try{p.Kill();}catch{}return r;}
                if(p.ExitCode!=0||!task.Wait(500))return r;
                using(var xml=XmlReader.Create(new StringReader(task.Result),new XmlReaderSettings{DtdProcessing=DtdProcessing.Ignore,XmlResolver=null})){
                    var doc=XDocument.Load(xml);
                    var gpu=doc.Root.Elements("gpu").FirstOrDefault();
                    if(gpu==null)return r;
                    r.Name=((string)gpu.Element("product_name")??"").Replace("NVIDIA GeForce ","").Replace(" Laptop GPU","");
                    var power=gpu.Element("gpu_power_readings")??gpu.Element("power_readings");
                    r.Watt=Num(power,"instant_power_draw");
                    if(r.Watt<0)r.Watt=Num(power,"power_draw");
                    if(r.Watt<0)r.Watt=Num(power,"average_power_draw");
                    r.Max=Num(power,"max_power_limit");r.Cap=Num(power,"current_power_limit");
                    if(r.Cap<0&&power!=null)r.Cap=Num(power.Element("gpu_ceiling_power_limit"),"current_power_limit");
                    if(r.Cap<0)r.Cap=Num(power,"enforced_power_limit");
                    var reasons=gpu.Descendants().Where(x=>x.Name.LocalName.EndsWith("_thermal_slowdown")).Select(x=>x.Value.Trim()).ToArray();
                    r.Thermal=reasons.Contains("Active")?1:reasons.Contains("Not Active")?0:-1;
                    r.Temp=Num(gpu.Element("temperature"),"gpu_temp");
                    r.Clock=Num(gpu.Element("clocks"),"graphics_clock");
                    r.Used=Num(gpu.Element("fb_memory_usage"),"used");
                }
            }
        }catch{}
        return r;
    }
}
partial class Desktop {
    [DllImport("ntdll.dll")] static extern int NtQueryTimerResolution(out uint min,out uint max,out uint current);
    Board board=new Board();
    DateTime boardNext;
    bool readingBoard;
    string resolutionMs="—";
    async void ReadBoard(){
        if(demo||readingBoard||DateTime.UtcNow<boardNext||(!extreme&&(!W.IsVisible||page!=0)))return;
        readingBoard=true;
        try{board=await Task.Run(()=>Board.Read());}
        finally{readingBoard=false;boardNext=DateTime.UtcNow.AddSeconds(board.Name==""?30:extreme&&!W.IsActive?15:3);}
    }
    void HardwareCards(Sample s){
        ReadBoard();resolutionMs=Plot.F(ExtremeKernel.CurrentTimerMs(),"0.00");
    }
}
}
