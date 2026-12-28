namespace VeinMiner;

// Root already broke in the normal packet path. Only a confirmed break expands the frontier.
internal sealed class Vein
{
    internal const int Limit=64, Radius=12, PerTick=4, Probes=24;
    internal static bool Ore(int type)=>type is 6 or 7 or 8 or 9 or 22 or 37 or 58 or 107 or 108 or 111
        or 166 or 167 or 168 or 169 or 204 or 211 or 221 or 222 or 223;
    internal static bool Progress(int type,bool hard,bool mechanical)=>type switch
    {
        107 or 108 or 111 or 221 or 222 or 223=>hard,
        211=>hard && mechanical,
        _=>Ore(type)
    };
    private readonly int startX,startY;
    private readonly Queue<(int X,int Y)> next=new();
    private readonly HashSet<(int,int)> seen=new();
    internal int Count{get;private set;}=1;
    internal bool Done=>Count>=Limit || next.Count==0;
    internal Vein(int x,int y)
    {
        startX=x;startY=y;
        seen.Add((x,y));
        Expand(x,y);
    }
    private void Expand(int x,int y)
    {
        for(int i=x-1;i<=x+1;i++)for(int j=y-1;j<=y+1;j++)
            if(Math.Abs(i-startX)<=Radius && Math.Abs(j-startY)<=Radius && seen.Add((i,j)))next.Enqueue((i,j));
    }
    internal void Step(Func<int,int,bool> breakTile)
    {
        int budget=Math.Min(Count+PerTick,Limit);
        for(int i=0;i<Probes && Count<budget && next.TryDequeue(out var at);i++)
        {
            if(!breakTile(at.X,at.Y))continue;
            Count++;
            Expand(at.X,at.Y);
        }
    }
}
