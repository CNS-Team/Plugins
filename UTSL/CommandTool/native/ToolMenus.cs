using TShockAPI;

namespace CommandTool;

public sealed partial class CommandToolPlugin
{
    private static string Prefix(string? kind,bool admin) =>
        kind is null ? "/工具" : admin ? "/工具 "+kind : "/"+kind;

    private static IEnumerable<ToolBinding> Bindings(ToolConfig config,string? kind) => kind switch
    {
        "开关"=>config.Switches,
        "标牌"=>config.Signs,
        "区域"=>config.Regions,
        null=>config.Signs.Cast<ToolBinding>().Concat(config.Switches).Concat(config.Regions),
        _=>throw new ArgumentException("请指定开关、区域或标牌。")
    };

    private static ToolBinding Find(ToolConfig config,string? kind,string id) =>
        Bindings(config,kind).SingleOrDefault(b=>b.Id.Equals(id,StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"没有找到{kind} ID「{id}」，请用 {Prefix(kind,true)} 列表 核对分类和完整 ID。");

    private static string Summary(ToolBinding b)
    {
        var position=b switch
        {
            PointBinding p=>$"({p.X},{p.Y})",
            RegionBinding r=>$"({r.XMin},{r.YMin})～({r.XMax},{r.YMax})",
            _=>""
        };
        string status=!b.Enabled?"禁用":b.Actions.Count==0?"无动作":"启用";
        return $"{b.Id} [{status}] {b.World} {position} · {b.Actions.Count} 条动作";
    }

    private void ListBindings(CommandExecutor e,string? kind,string cmd,List<string> p)
    {
        const int size=6;
        var items=Bindings(_settings,kind).ToArray();
        int pages=Math.Max(1,(items.Length+size-1)/size);
        int page=1;
        if(p.Count>2 || (p.Count==2 && (!int.TryParse(p[1],out page) || page<1 || page>pages)))
            throw new ArgumentException($"页码范围 1～{pages}，例如 {cmd} 列表 1。");
        e.SendInfoMessage($"{kind??"全部绑定"} · {items.Length} 项 · 第 {page}/{pages} 页");
        foreach(var item in items.Skip((page-1)*size).Take(size))
        {
            string label=kind!=null?"":item is RegionBinding?"区域 ":_settings.Signs.Contains((PointBinding)item)?"标牌 ":"开关 ";
            e.SendInfoMessage(label+Summary(item));
        }
        if(page<pages)e.SendInfoMessage($"下一页：{cmd} 列表 {page+1}");
        if(items.Length==0)e.SendInfoMessage($"还没有绑定，用 {cmd} 帮助 查看建立步骤。");
    }

    private static void Describe(CommandExecutor e,ToolBinding b,bool draft)
    {
        e.SendInfoMessage((draft?"草稿 · ":"")+Summary(b));
        e.SendInfoMessage($"冷却 {b.CooldownMs/1000d:0.###} 秒"+(b is RegionBinding r?$" · 停留 {r.DwellMs/1000d:0.###} 秒 · 优先级 {r.Priority}":"")
            +(string.IsNullOrWhiteSpace(b.UsePermission)?"":" · 需要 "+b.UsePermission));
        for(int i=0;i<b.Actions.Count;i++)
        {
            var a=b.Actions[i];
            e.SendInfoMessage($"{i+1}. {a.Command}"+(a.AsAdmin?" [管理员执行]":"")
                +(string.IsNullOrEmpty(a.GrantPermission)?"":" [临时权限]")+(a.ReplyToPlayer?" [回复玩家]":""));
        }
    }

    private static string IdArgument(string id)=>id.Any(char.IsWhiteSpace)||id.Contains('"')||id.Contains('\\')?ToolText.Quote(id):id;

    private static int ActionIndex(string text,int count,string view)
    {
        if(count==0)throw new ArgumentException("没有可删除的动作，请先添加指令。");
        if(!int.TryParse(text,out int n) || n<1 || n>count)
            throw new ArgumentException($"动作序号为 1～{count}，用 {view} 核对。");
        return n-1;
    }

    private void Help(CommandExecutor e,string? kind,bool admin)
    {
        if(kind is null)
        {
            e.SendInfoMessage("指令工具 · 输入分类命令查看步骤");
            e.SendInfoMessage($"/工具 开关  · 拉杆、小开关、压力板（{_settings.Switches.Count}）");
            e.SendInfoMessage($"/工具 区域  · 进入或停留后执行（{_settings.Regions.Count}）");
            e.SendInfoMessage($"/工具 标牌  · 点击标牌执行（{_settings.Signs.Count}）");
            e.SendInfoMessage("/工具 列表 [页] ｜ /工具 世界 ｜ /工具 重载 ｜ /工具 取消");
            e.SendInfoMessage("旧配置导入请先用 /工具 迁移预览 <commandtool|signcommand> <路径> [世界]");
            return;
        }
        string cmd=Prefix(kind,admin);
        if(kind=="区域")
        {
            e.SendInfoMessage("区域 · 站在一个角输入 /工具 区域 点1，再到对角输入 /工具 区域 点2");
            e.SendInfoMessage("要按人物占地框选，改用 /工具 区域 占位1 和 占位2，可加 2x3。");
            e.SendInfoMessage("/工具 区域 建立 门口 3  · 门口为 ID，停留 3 秒，省略秒数即进入时执行");
            e.SendInfoMessage("/工具 区域 指令 门口 /rules  · 立即保存。删一条用 /工具 区域 删除动作 门口 1");
            e.SendInfoMessage("/工具 区域 查看  · 查脚下图格。/工具 区域 取消  · 放弃选点并恢复挖掘");
        }
        else
        {
            string target=kind=="开关"?"拉杆任意格、小开关或压力板":"要绑定的标牌";
            e.SendInfoMessage($"{cmd} 选择  · 5 分钟内点击{target}，再次选择可编辑已有绑定");
            e.SendInfoMessage($"{cmd} 添加 /rules  · 每条指令添加一次。{cmd} 冷却 3  · 间隔 3 秒");
            e.SendInfoMessage($"{cmd} 查看  · 查看草稿。{cmd} 删除动作 1  · 移除草稿第 1 条动作");
            e.SendInfoMessage($"{cmd} 完成  · 保存。{cmd} 取消  · 放弃。{cmd} 删除  · 立即解绑所选实体");
        }
        e.SendInfoMessage($"{cmd} 列表 [页]"+(admin?$" ｜ {cmd} 查看 <ID>":""));
        if(admin) e.SendInfoMessage($"{cmd} 启用 <ID> [世界] ｜ {cmd} 禁用 <ID> ｜ {cmd} 删除绑定 <ID>");
    }
}
