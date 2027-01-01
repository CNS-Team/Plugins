using VeinMiner;

void Must(bool ok,string what){if(!ok)throw new Exception(what);}
Must(!Vein.Ore(0) && !Vein.Ore(1) && !Vein.Ore(21) && !Vein.Ore(65535),"ore allowlist");
Must(Vein.Ore(6) && Vein.Ore(211) && Vein.Ore(223),"ore");
Must(!Vein.Progress(107,false,true) && Vein.Progress(107,true,false),"hardmode");
Must(!Vein.Progress(211,true,false) && Vein.Progress(211,true,true),"chlorophyte");
var job=new Vein(0,0);
var visited=new HashSet<(int,int)>();
int frames=0;
while(!job.Done)
{
    int reads=0,dug=0;
    job.Step((x,y)=>{reads++;Must(visited.Add((x,y)) && (x,y)!=(0,0),"one visit");
        Must(Math.Max(Math.Abs(x),Math.Abs(y))<=Vein.Radius,"radius");dug++;return true;});
    Must(reads<=Vein.Probes && dug<=Vein.PerTick && ++frames<100,"frame bound");
}
Must(job.Count==Vein.Limit && visited.Count==Vein.Limit-1 && frames>1,"large vein bound");
job=new Vein(0,0);
var ore=new HashSet<(int,int)>{(1,0),(3,0),(4,0),(-1,-1)};
while(!job.Done)job.Step((x,y)=>ore.Remove((x,y)));
Must(ore.SetEquals([(3,0),(4,0)]) && job.Count==3,"gap blocks traversal");
job=new Vein(0,0);
int tries=0;
job.Step((x,y)=>{tries++;return false;});
Must(job.Done && tries==8 && job.Count==1,"denied neighbors");
Console.WriteLine($"PASS veins, limit={Vein.Limit}, frame={Vein.PerTick}, probes={Vein.Probes}, frames={frames}");
