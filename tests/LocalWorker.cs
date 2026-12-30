using System;
using System.Diagnostics;
using System.Threading;
class LocalWorker {
    static void Main(){
        var t=Stopwatch.StartNew();
        while(t.ElapsedMilliseconds<4000)Thread.SpinWait(4096);
    }
}
