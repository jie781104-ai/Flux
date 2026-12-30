using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Flux {
class Cores {
    readonly Dictionary<string,CounterSample> previous=new Dictionary<string,CounterSample>();
    Task<double[]> next;
    DateTime retry;
    public double[] Values=new double[0];
    readonly CounterStream cpuCounter=new CounterStream(@"\Processor(*)\% Processor Time");
    double[] Read(){
        double[] direct;
        if(cpuCounter.Cpu(out direct))return direct;
        try{
            var table=new PerformanceCounterCategory("Processor").ReadCategory()["% Processor Time"];
            var values=Enumerable.Repeat(-1.0,Environment.ProcessorCount).ToArray();
            foreach(InstanceData item in table.Values){
                int i;CounterSample last;
                if(!int.TryParse(item.InstanceName,out i)||i<0||i>=values.Length)continue;
                if(previous.TryGetValue(item.InstanceName,out last))
                    values[i]=Math.Max(0,Math.Min(100,CounterSample.Calculate(last,item.Sample)));
                previous[item.InstanceName]=item.Sample;
            }
            return values;
        }catch{return new double[0];}
    }
    public void Poll(Sample s){
        if(next!=null&&next.IsCompleted){
            Values=next.Result;next=null;
            if(Values.Length==0)retry=DateTime.UtcNow.AddSeconds(60);
        }
        if(next==null&&DateTime.UtcNow>=retry)next=Task.Run(()=>Read());
        s.Hot=Values.DefaultIfEmpty(-1).Max();
    }
    // Read an existing hardware-monitor provider only. Never install a kernel driver.
    public static double Temperature(){
        foreach(var ns in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"})try{
            using(var query=new ManagementObjectSearcher(ns,"SELECT Identifier,Name,Value FROM Sensor WHERE SensorType='Temperature'"))
            using(var rows=query.Get()){
                double top=-1;
                foreach(ManagementObject row in rows)using(row){
                    var id=(""+row["Identifier"]).ToLowerInvariant();
                    if(!id.Contains("cpu")||row["Value"]==null)continue;
                    double v=Convert.ToDouble(row["Value"]);if(v>0&&v<150)top=Math.Max(top,v);
                }
                if(top>0)return top;
            }
        }catch{}
        return -1;
    }
}
sealed class CorePlot:FrameworkElement {
    public double[] Values=new double[0];
    public CorePlot(){Height=32;ToolTip="等待逻辑处理器采样";}
    protected override void OnRender(DrawingContext d){
        if(Values.Length==0||ActualWidth<=0)return;
        double dx=ActualWidth/Values.Length;
        for(int i=0;i<Values.Length;i++){
            double w=Math.Max(1,dx-3),v=Values[i];
            d.DrawRoundedRectangle((Brush)FindResource("Grid"),null,new Rect(i*dx,0,w,Height),3,3);
            if(v<0)continue;
            double h=Math.Max(1,v*Height/100);
            d.DrawRoundedRectangle((Brush)FindResource(v>=90?"Amber":"Violet"),null,new Rect(i*dx,Height-h,w,h),3,3);
        }
    }
}
partial class Desktop {
    readonly Cores cores=new Cores();
    readonly CorePlot corePlot=new CorePlot();
    double cpuDegrees=-1;
    bool readingCpu;
    DateTime nextCpu;
    async void ReadHeat(){
        if(readingCpu||DateTime.UtcNow<nextCpu||demo)return;
        readingCpu=true;
        try{cpuDegrees=await Task.Run(()=>Cores.Temperature());}
        finally{readingCpu=false;nextCpu=DateTime.UtcNow.AddSeconds(cpuDegrees>0?8:120);}
    }
    void VitalTick(Sample s){
        cores.Poll(s);
        s.Logical=cores.Values.Select(v=>v<0?-1:(int)Math.Round(v)).ToArray();
        if(s.Game&&!W.IsActive){
            // Avoid WMI and spawning nvidia-smi during gameplay.
            s.GpuTemp=BoardSensor.Read(out s.Thermal);
        }else{
            if(extreme||W.IsVisible)ReadHeat();
            if(extreme&&s.Game)ReadBoard();
            s.GpuTemp=board.Temp;s.Thermal=board.Thermal;s.CpuTemp=cpuDegrees;
        }
        if(W.IsVisible&&(!s.Game||W.IsActive))PaintCores(s);
    }
    void PaintCores(Sample s){
        corePlot.Values=cores.Values;corePlot.InvalidateVisual();
        corePlot.ToolTip=String.Join("    ",cores.Values.Select((v,i)=>"CPU "+i+"  "+N(v,"%")));
        coreStatus.Text=cores.Values.Length+" 个逻辑处理器   ·   最忙 "+N(s.Hot,"%")+"   ·   CPU 温度 "+(s.CpuTemp>0?N(s.CpuTemp," °C"):"未提供");
        heatStatus.Text="GPU "+N(s.GpuTemp," °C")+"   ·   "+(s.Thermal==1?"检测到温度限频":s.Thermal==0?"未报温度限频":"限频状态未提供");
    }
}
}
