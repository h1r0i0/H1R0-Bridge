using Bridge.Core;
int count=0;
void Check(bool ok,string name) { if(!ok) throw new Exception(name); Console.WriteLine("PASS "+name); count++; }
var clock=new FakeTime(); var gate=new SessionGate(clock);
Check(!gate.Allows(Permission.Diagnostics),"default deny");
gate.GrantLocal(Permission.Diagnostics|Permission.Screen,TimeSpan.FromSeconds(10));
Check(gate.Allows(Permission.Screen),"explicit permission");
Check(!gate.Allows(Permission.Input),"ungranted input");
clock.Advance(10); Check(!gate.Allows(Permission.Screen),"lease expiry");
gate.GrantLocal(Permission.Screen,TimeSpan.FromSeconds(10)); gate.SetGaming(true); Check(!gate.Allows(Permission.Screen),"game revokes");
bool blocked=false;try{gate.GrantLocal(Permission.Screen,TimeSpan.FromSeconds(10));}catch(InvalidOperationException){blocked=true;}
Check(blocked,"cannot grant screen while gaming");
gate.SetGaming(false); Check(!gate.Allows(Permission.Screen),"game exit does not restore");
gate.GrantLocal(Permission.Diagnostics,TimeSpan.FromSeconds(10)); gate.Stop(); Check(!gate.Allows(Permission.Diagnostics),"stop");
var chords=new ChordEngine(); chords.Set("assistant",["mouse4","mouse5"]);
Check(chords.Change("mouse5",true).Count==0,"first mouse button");
Check(chords.Change("mouse4",true).SequenceEqual(new[]{"assistant"}),"two mouse buttons");
Check(chords.Change("mouse4",true).Count==0,"repeat ignored");
chords.Change("mouse5",false); Check(chords.Change("mouse5",true).Count==1,"rearm on release");
chords.Reset(); chords.Change("mouse4",true,true); Check(chords.Change("mouse5",true).Count==0,"synthetic ignored");
bool conflict=false;try { chords.Set("bad",["mouse4"]); } catch(InvalidOperationException){conflict=true;}
Check(conflict,"subset conflict");
chords.Remove("assistant");chords.Set("wheel",["mouse4","wheel-up"]);chords.Change("mouse4",true);Check(chords.Change("wheel-up",true).Count==1,"wheel chord");chords.Change("wheel-up",false);Check(chords.Change("wheel-up",true).Count==1,"wheel pulse rearm");
Check(new CaptureBounds(-1920,0,4480,1440).IsValid,"dual monitor negative origin");
Check(new CaptureBounds(0,-1080,2560,2520).IsValid,"vertical monitor arrangement");
Check(!new CaptureBounds(0,0,0,1440).IsValid,"zero screen rejected");
Check(!new CaptureBounds(0,0,int.MaxValue,int.MaxValue).IsValid,"oversized screen rejected");
Check(!new CaptureBounds(int.MaxValue,0,100,100).IsValid,"coordinate overflow rejected");
Console.WriteLine($"{count} checks passed");
sealed class FakeTime : TimeProvider { long stamp; public override long TimestampFrequency=>1; public override long GetTimestamp()=>stamp; public void Advance(long seconds)=>stamp+=seconds; }
