using System;
using System.Linq;
namespace Flux{
class Connectivity {
 static WirelessReport Ready(){return new WirelessReport{link=true,ip="10.0.0.4",gateway="10.0.0.1",route=true,tested=true};}
 static void Check(string want,Action<WirelessReport> edit){
  var r=Ready();edit(r);r.Decide();if(want!=r.code)throw new Exception(want+" -> "+r.code);
  Console.WriteLine(want+" passed");
 }
 [STAThread]static void Main(){
  Check("dns",r=>r.tcp=2);
  Check("portal",r=>r.web=2);
  Check("web",r=>{r.resolved=2;r.tcp=1;});
  Check("upstream",r=>r.gatewayReply=true);
  Check("unclear",r=>{});
  Check("ok",r=>{r.web=1;r.https=true;r.resolved=2;});
  Check("address",r=>r.ip="");
  Check("gateway",r=>r.gateway="");
  Check("offline",r=>r.link=false);
  Check("other",r=>r.route=false);
  Check("changed",r=>r.changed=true);
  Check("partial",r=>{r.resolved=1;r.https=true;});
  Check("timeout",r=>r.tested=false);
  var first=Ready();first.code="unclear";first.pathKey="wifi1";
  var now=Ready();now.code="unclear";now.pathKey="wifi1";
  if(Wireless.ResolveAction(first,now,false)!="lease"||Wireless.ResolveAction(first,now,true)!="busy")throw new Exception("lease");
  now.code="dns";if(Wireless.ResolveAction(first,now,false)!="different")throw new Exception("new diagnosis");
  first.code="dns";if(Wireless.ResolveAction(first,now,false)!="flush")throw new Exception("flush");
  now.code="ok";if(Wireless.ResolveAction(first,now,false)!="already")throw new Exception("online");
  now.pathKey="wifi2";if(Wireless.ResolveAction(first,now,false)!="changed")throw new Exception("changed");
  if(Wireless.Plan("portal")!="login"||Wireless.Plan("other")!="")throw new Exception("portal / VPN");
  if(Updater.ParseRelease("{\"tag_name\":\"v11.0.0\"}")!="")throw new Exception("same version");
  if(Updater.ParseRelease("{\"tag_name\":\"v11.0.1\"}")!="11.0.1"||Updater.ParseRelease("{\"tag_name\":\"v8.0.2\"}")!="")throw new Exception("version");
  var d=Ready();d.pathKey="link";d.tcp=1;d.Decide();
  if(!Wireless.CanAuto(d)||Wireless.CanReconnect(d))throw new Exception("dns guard");
  d.tcp=0;d.Decide();if(Wireless.CanAuto(d)||!Wireless.CanReconnect(d))throw new Exception("ambiguous path");
  d.changed=true;if(Wireless.CanAuto(d)||Wireless.CanReconnect(d))throw new Exception("stale link");
  Console.WriteLine("Repair decisions, stale reports, games, release checks PASS");
  if(Environment.GetEnvironmentVariable("FLUX_TEST_OFFLINE")=="1"){Console.WriteLine("No live probes requested");return;}
  var live=Wireless.Check().GetAwaiter().GetResult();
  Console.WriteLine("Driver="+live.device+" "+live.driver+" neighbor="+live.neighbor+" events="+live.disconnects);
  Console.WriteLine("Live: "+live.code+" wlan="+live.link+" gateway="+live.gatewayReply+" tcp="+live.tcp+" dns="+live.resolved+" http="+live.web+" https="+live.https+" localOnly="+Wireless.LocalOnly());
 }
}}
