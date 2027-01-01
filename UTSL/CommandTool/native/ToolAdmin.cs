using System.Globalization;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace CommandTool;

public sealed partial class CommandToolPlugin
{
    protected override void OnHidden(ref ReadonlyEventArgs<MessageEvent> args)
    {
        if(!_running||args.Handled)return;
        string text=args.Content.Text.Trim();bool allowBare=args.Content.Sender.IsServer;
        bool prefix=(!string.IsNullOrEmpty(Commands.Specifier)&&text.StartsWith(Commands.Specifier,StringComparison.Ordinal))
            ||(!string.IsNullOrEmpty(Commands.SilentSpecifier)&&text.StartsWith(Commands.SilentSpecifier,StringComparison.Ordinal));
        if(!prefix&&!allowBare)return;
        // 先精确识别根命令再解析，非法引号也不落入公开审计路径。
        string body=text;
        foreach(string spec in new[]{Commands.Specifier,Commands.SilentSpecifier}.Where(s=>!string.IsNullOrEmpty(s)).OrderByDescending(s=>s.Length))
            if(body.StartsWith(spec,StringComparison.Ordinal)){body=body[spec.Length..];break;}
        string root=body.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"";
        if(!ToolText.IsManagement(root))return;
        args.Handled=true;args.StopPropagation=true;
        var sender=args.Content.Sender;var executor=new CommandExecutor(sender.SourceServer,sender.UserId);
        ToolActor? actor=sender.IsClient&&sender.SourceServer is not null?ToolActor.Capture(sender.SourceServer,sender.UserId):null;
        if(sender.IsClient&&actor is null)return;
        try
        {
            lock(_gate)
            {
                string? aliasKind=root.ToLowerInvariant() switch
                {
                    "开关" or "kg" or "switch"=>"开关",
                    "标牌" or "sign" or "signcommand" or "sc"=>"标牌",
                    "区域传送" or "ctregion"=>"区域",
                    _=>null
                };
                bool admin=executor.HasPermission(_settings.AdminPermission);
                if(!admin && !HasLegacyPermission(executor,aliasKind))
                {
                    executor.SendErrorMessage("无权管理指令工具。");
                    return;
                }
                if(!ToolText.TryParse(text,out _,out var p))
                {
                    executor.SendErrorMessage("参数过长或双引号未闭合。含空格的 ID 请用英文双引号括起来。");
                    return;
                }
                Admin(executor,actor,aliasKind,p,admin);
            }
        }
        catch(Exception e) when(e is ArgumentException or IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {executor.SendErrorMessage("未保存："+e.Message);}
    }
    private bool Select(ToolPlayerState state,string kind,ToolEntity entity)
    {
        if(state.Selecting is not { } selecting || state.SelectionUntil<Environment.TickCount64)return false;
        bool admin=state.Actor.TS.HasPermission(_settings.AdminPermission);
        string cmd=Prefix(selecting,admin);
        if(selecting!=kind)
        {
            state.Actor.TS.SendErrorMessage($"正在选择{selecting}，请点击{selecting}，或用 {cmd} 取消。");
            return true;
        }
        state.Selecting=null;state.SelectedKind=kind;state.SelectedX=entity.X;state.SelectedY=entity.Y;state.SelectedText=entity.Text;
        var source=kind=="标牌"?_settings.Signs:_settings.Switches;
        var old=Point(source,state.Actor.Source,entity);
        // 已禁用或暂无动作的记录也可由管理员原位编辑，不改变启用状态。
        if(old is null && admin)
            old=source.FirstOrDefault(p=>InWorld(p,state.Actor.Source)&&entity.Contains(p.X,p.Y));
        state.Draft=old is null?new PointBinding {Id=(kind=="标牌"?"sign-":"switch-")+Guid.NewGuid().ToString("N")[..10],World=state.Actor.Source.Name,X=entity.X,Y=entity.Y,Text=entity.Text}:
            Newtonsoft.Json.JsonConvert.DeserializeObject<PointBinding>(Newtonsoft.Json.JsonConvert.SerializeObject(old));
        // 旧拉杆绑定可能用右下角坐标；编辑完成统一为左上锚点，不影响导入原记录。
        state.Draft!.X=entity.X;state.Draft.Y=entity.Y;
        string description=old is null?"新绑定":$"{old.Id}，{old.Actions.Count} 条动作"+(old.Enabled?"":"，已禁用");
        state.Actor.TS.SendSuccessMessage($"已选中{kind} ({entity.X},{entity.Y})，{description}。");
        state.Actor.TS.SendInfoMessage($"{cmd} 添加 /rules ｜ {cmd} 查看 ｜ {cmd} 完成 保存 ｜ {cmd} 取消 放弃");
        return true;
    }
    private bool HasLegacyPermission(CommandExecutor e,string? kind) => kind switch
    {
        "开关"=>e.HasPermission("开关"),
        "标牌"=>!string.IsNullOrWhiteSpace(_settings.LegacySignBindPermission) && e.HasPermission(_settings.LegacySignBindPermission),
        _=>false
    };

    private void Admin(CommandExecutor e,ToolActor? actor,string? kind,List<string> p,bool unifiedAdmin)
    {
        // 老别名直接选实体；统一入口的三个分类默认只展示菜单。
        bool quickSelect=kind is "开关" or "标牌";
        if(kind is null && p.Count>0 && p[0] is "标牌" or "开关" or "区域")
        {
            kind=p[0]; p=p.Skip(1).ToList();
        }
        string sub=p.FirstOrDefault()??(quickSelect?"选择":"帮助");
        string cmd=Prefix(kind,unifiedAdmin);
        if(sub is "帮助" or "help" or "菜单" or "?") {Help(e,kind,unifiedAdmin);return;}
        if(sub is "列表" or "list") {ListBindings(e,kind,cmd,p);return;}

        bool deleteById=sub=="删除绑定" || (sub=="删除" && (kind=="区域" || (p.Count>1 && !int.TryParse(p[1],out _))));
        bool details=sub is "查看" or "查询" or "详情";
        if(!unifiedAdmin && (kind is not ("开关" or "标牌") || deleteById || (details && p.Count>1)
            || sub is not ("选择" or "重选" or "重绑" or "取消" or "添加" or "add" or "冷却" or "权限忽略" or "提权" or "删除" or "删除动作" or "完成" or "save" or "查看" or "查询" or "详情")))
            throw new ArgumentException($"兼容权限仅可编辑所选{kind}，请用 {cmd} 选择。按 ID 管理需 {_settings.AdminPermission}。");
        if(details && kind=="区域" && p.Count==1 && actor!=null)
        {
            ListHere(e,actor);
            return;
        }
        if(details && (p.Count>1 || kind=="区域"))
        {
            if(p.Count!=2)throw new ArgumentException($"用 {cmd} 查看 <ID>，ID 可从 {cmd} 列表 获取。");
            Describe(e,Find(_settings,kind,p[1]),false);return;
        }
        if(deleteById || sub is "启用" or "禁用")
        {
            ManageBinding(e,kind,p,deleteById);
            return;
        }
        if(kind is null && unifiedAdmin)
        {
            if(sub is "重载" or "reload") {Reload();e.SendInfoMessage("已请求重载；无效配置会保留上次有效版本，详情见服务端日志。");return;}
            if(sub is "迁移" or "迁移预览")
            {
                if(p.Count<3)throw new ArgumentException("/工具 迁移 <commandtool|signcommand> <旧json完整路径> [归属世界]");
                string path=Path.GetFullPath(p[2]);if(!path.EndsWith(".json",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("仅能导入JSON配置。");
                var info=new FileInfo(path);if(!info.Exists||info.Length>4*1024*1024)throw new ArgumentException("旧文件不存在或超过4MB。");
                string? world=p.Count>3?p[3]:null;if(world is not null&&Resolve(world) is null)throw new ArgumentException("归属世界必须唯一存在，请使用准确世界名。");
                var imported=ToolMigration.Import(_settings,File.ReadAllText(path),p[1],world);
                if(sub=="迁移预览")
                {
                    e.SendInfoMessage($"预览：新增标牌{imported.Signs.Count-_settings.Signs.Count}、开关{imported.Switches.Count-_settings.Switches.Count}、区域{imported.Regions.Count-_settings.Regions.Count}；所有来源文件未修改。");
                    foreach(var note in imported.MigrationNotes.Except(_settings.MigrationNotes).Take(8))e.SendInfoMessage(note);
                    e.SendInfoMessage("确认后以相同参数执行 /工具 迁移，才写入统一配置并备份上一版。");return;
                }
                imported.MigrationNotes.Add("迁移来源（原文件未改动）："+path);Save(imported);
                e.SendSuccessMessage("已写入新版统一配置并备份上一版，旧文件未修改；无世界归属的项目保持禁用，请指定世界后启用。");return;
            }
            if(sub=="世界") {foreach(var s in UnifiedServerCoordinator.Servers)e.SendInfoMessage($"{s.Name} / {s.worldDataProvider?.WorldFileName} [{(s.IsRunning?"运行":"停止")}]");return;}
        }
        if(actor is null)throw new ArgumentException("请在游戏内点击实体或选点。查询请用 "+cmd+" 列表。");
        var state=State(actor);
        if(kind=="区域")
        {
            if(sub=="取消"){state.Corner=null;state.Corner2=null;e.SendInfoMessage("已取消区域选点，可正常挖掘。");return;}
            RegionAdmin(e,actor,state,p);return;
        }
        PointAdmin(e,actor,state,kind,p,sub,unifiedAdmin);
    }


    private void ListHere(CommandExecutor e,ToolActor actor)
    {
        var feet=PointBox(actor);
        var here=_settings.Regions.Where(r=>InWorld(r,actor.Source) && r.Contains(feet.XMin,feet.YMin))
            .OrderByDescending(r=>r.Priority).ThenBy(r=>r.Id,StringComparer.OrdinalIgnoreCase).ToArray();
        if(here.Length==0)e.SendInfoMessage("脚下图格没有区域。用 /工具 区域 列表 查看全部，或用 /工具 区域 点1 开始选区。");
        else
        {
            e.SendInfoMessage($"脚下图格 ({feet.XMin},{feet.YMin}) 共 {here.Length} 个区域。用 /工具 区域 查看 <ID> 查看动作。");
            foreach(var match in here.Take(6))e.SendInfoMessage(Summary(match));
        }
    }

    private void ManageBinding(CommandExecutor e,string? kind,List<string> p,bool deleteById)
    {
        string sub=p[0],cmd=Prefix(kind,true);
        if(p.Count<2 || p.Count>(deleteById?2:3))throw new ArgumentException($"用 {cmd} {sub} <ID>，可先查 {cmd} 列表。");
        var copy=ToolValidation.Snapshot(_settings);
        var b=Find(copy,kind,p[1]);
        if(deleteById)
        {
            if(b is RegionBinding region)copy.Regions.Remove(region);
            else {copy.Signs.Remove((PointBinding)b);copy.Switches.Remove((PointBinding)b);}
        }
        else
        {
            if(p.Count>2)b.World=(Resolve(p[2])??throw new ArgumentException("世界不存在或不唯一，请用 /工具 世界 核对。")).Name;
            b.Enabled=sub=="启用";
        }
        Save(copy);
        e.SendSuccessMessage($"已{(deleteById?"删除":sub)}{kind} {b.Id}。");
    }

    private void PointAdmin(CommandExecutor e,ToolActor actor,ToolPlayerState state,string? kind,List<string> p,string sub,bool unifiedAdmin)
    {
        string cmd=Prefix(kind,unifiedAdmin);
        if(sub is "选择" or "重选" or "重绑")
        {
            if(kind is null)throw new ArgumentException("/工具 标牌 选择 或 /工具 开关 选择");
            if(p.Count>1)throw new ArgumentException($"只需输入 {cmd} 选择，然后点击实体。");
            state.Selecting=kind;state.Draft=null;state.SelectedKind=null;state.SelectionUntil=Environment.TickCount64+300000;
            string target=kind=="开关"?"拉杆任意格、小开关或压力板":"目标标牌";
            e.SendInfoMessage($"5 分钟内请靠近并点击{target}，本次点击不执行绑定。放弃用 {cmd} 取消。");return;
        }
        var selected=state.SelectedKind??state.Selecting;
        if(kind!=null && selected!=null && selected!=kind && state.SelectionUntil>=Environment.TickCount64)
            throw new ArgumentException($"当前选择的是{selected}。请先取消，或用 {cmd} 选择 重新选取。");
        if(sub=="取消")
        {
            state.Selecting=null;state.Draft=null;state.SelectedKind=null;state.SelectionUntil=0;
            if(kind is null){state.Corner=null;state.Corner2=null;}
            e.SendInfoMessage($"已取消{kind??"全部"}未保存的操作。");return;
        }
        if(kind is null && selected!=null)cmd=Prefix(selected,unifiedAdmin);
        if(sub is "查看" or "查询" or "详情")
        {
            var currentDraft=Draft(state,cmd);
            if(unifiedAdmin)Describe(e,currentDraft,true);
            else e.SendInfoMessage("草稿 · "+Summary(currentDraft));
            return;
        }
        switch(sub)
        {
            case "添加":case "add":case "指令":
                var draft=Draft(state,cmd);if(p.Count<2)throw new ArgumentException($"请写出指令，例如 {cmd} 添加 /rules");
                AddAction(draft,p,1);
                e.SendInfoMessage($"已暂存第 {draft.Actions.Count} 条：{draft.Actions[^1].Command}。继续添加或用 {cmd} 完成 保存，{cmd} 取消 放弃。");return;
            case "权限忽略":case "提权":
                if(p.Count!=2||!bool.TryParse(p[1],out bool admin))throw new ArgumentException($"{cmd} 提权 true|false");
                foreach(var a in Draft(state,cmd).Actions.Where(a=>a.Kind=="指令"))a.AsAdmin=admin;
                e.SendInfoMessage("执行身份已暂存；仅绑定的固定指令获得本次调用的权限，不修改共享用户组。");return;
            case "冷却":
                if(p.Count!=2)throw new ArgumentException($"例如 {cmd} 冷却 3");Draft(state,cmd).CooldownMs=Seconds(p[1]);e.SendInfoMessage($"冷却已暂存，用 {cmd} 完成 保存。");return;
            case "删除动作":
                if(p.Count!=2)throw new ArgumentException($"请指定动作序号，例如 {cmd} 删除动作 1。");
                goto case "删除";
            case "删除":
                if(p.Count>2)throw new ArgumentException($"一次只能删除一条动作，请用 {cmd} 删除 <序号>。");
                if(p.Count==1)
                {
                    var d=Draft(state,cmd);
                    var copy=ToolValidation.Snapshot(_settings);
                    var points=state.SelectedKind=="标牌"?copy.Signs:copy.Switches;
                    if(points.RemoveAll(b=>b.Id==d.Id)==0)
                        throw new ArgumentException($"这个实体尚未绑定，放弃草稿请用 {cmd} 取消。");
                    Save(copy);e.SendSuccessMessage($"已解除{state.SelectedKind} {d.Id} 的绑定。");return;
                }
                var actions=Draft(state,cmd).Actions;
                int index=ActionIndex(p[1],actions.Count,cmd+" 查看");
                actions.RemoveAt(index);
                e.SendInfoMessage(actions.Count==0
                    ? $"草稿已无动作。请用 {cmd} 添加 /rules，或用 {cmd} 取消 放弃。"
                    : $"已移除草稿动作，输入 {cmd} 完成 保存。");
                return;
            case "完成":case "save":
                var point=Draft(state,cmd);if(point.Actions.Count==0)throw new ArgumentException($"草稿没有动作。请先用 {cmd} 添加 /rules，或用 {cmd} 取消。");
                var current=state.SelectedKind=="标牌"?ToolEntities.Sign(actor.Source,point.X,point.Y):ToolEntities.Switch(actor.Source,point.X,point.Y);
                if(current is null)throw new ArgumentException("选中的实体已不存在。");
                var config=ToolValidation.Snapshot(_settings);var list=state.SelectedKind=="标牌"?config.Signs:config.Switches;
                int existing=list.FindIndex(b=>b.Id==point.Id);
                if(existing<0)list.Add(point);else list[existing]=point;
                Save(config);
                e.SendSuccessMessage($"已保存{state.SelectedKind} {point.Id}，共 {point.Actions.Count} 条动作。"+
                    (point.Enabled?$"用 {cmd} 列表 核对。":$"仍为禁用状态，启用请用 {cmd} 启用 {IdArgument(point.Id)}。"));
                return;
            default:throw new ArgumentException($"未识别“{sub}”，输入 {cmd} 帮助 查看示例。");
        }
    }

    private static void AddAction(ToolBinding binding,List<string> p,int start)
    {
        if(binding.Actions.Count>=32)throw new ArgumentException("单个绑定最多 32 条动作，请先删除不需要的动作。");
        string command=p.Count==start+1?p[start]:string.Join(" ",p.Skip(start).Select(s=>s.Any(char.IsWhiteSpace)?ToolText.Quote(s):s));
        if(!ToolText.TryParse(command,out var root,out _)||ToolText.IsManagement(root))
            throw new ArgumentException("指令无效或为管理指令，禁止自绑定。可用 /rules 作为普通指令示例。");
        binding.Actions.Add(new ToolAction {Command=command});
    }

    private void RegionAdmin(CommandExecutor e,ToolActor actor,ToolPlayerState state,List<string> p)
    {
        string which=p[0];
        if(which is "点1" or "set1" or "pos1")
        {
            state.SelectionMode="point";state.Corner=PointBox(actor);state.Corner2=null;
            e.SendInfoMessage($"点1已设置：单格 ({state.Corner.Value.XMin},{state.Corner.Value.YMin})。走到对角输入 /工具 区域 点2。选区时不能挖掘，放弃用 /工具 区域 取消。");return;
        }
        if(which is "点2" or "set2" or "pos2")
        {
            if(state.SelectionMode!="point"||state.Corner is null)throw new ArgumentException("先 /工具 区域 点1 再点2。");
            state.Corner2=PointBox(actor);
            e.SendInfoMessage($"点2已设置：单格 ({state.Corner2.Value.XMin},{state.Corner2.Value.YMin})。例如 /工具 区域 建立 门口 3，或用 /工具 区域 取消。");return;
        }
        if(which is "占位1" or "area1" or "foot1")
        {
            state.Corner=SelectionBox(actor,p.Count>1?p[1]:null);state.SelectionMode="footprint";state.Corner2=null;
            var b=state.Corner.Value;
            e.SendInfoMessage($"占位1已设置：X {b.XMin}～{b.XMax}，Y {b.YMin}～{b.YMax}。到对角输入 /工具 区域 占位2{(p.Count>1?" "+p[1]:"")}，放弃用 /工具 区域 取消。");return;
        }
        if(which is "占位2" or "area2" or "foot2")
        {
            if(state.SelectionMode!="footprint"||state.Corner is null)throw new ArgumentException("先 /工具 区域 占位1 再占位2。");
            state.Corner2=SelectionBox(actor,p.Count>1?p[1]:null);
            var b=state.Corner2.Value;
            e.SendInfoMessage($"占位2已设置：X {b.XMin}～{b.XMax}，Y {b.YMin}～{b.YMax}。例如 /工具 区域 建立 门口 3，或用 /工具 区域 取消。");return;
        }
        if(which=="建立")
        {
            if(state.Corner is not { } c||p.Count is <2 or >3)throw new ArgumentException("先 /工具 区域 点1、点2（单格点）或 占位1、占位2（玩家占位框），再 /工具 区域 建立 <ID> [停留秒]");
            var second=state.Corner2??(state.SelectionMode=="point"?PointBox(actor):SelectionBox(actor,null));
            var id=p[1].Trim();if(id.Length==0)throw new ArgumentException("区域ID不能为空。");
            AddRegion(new RegionBinding {Id=id,World=actor.Source.Name,
                XMin=Math.Min(c.XMin,second.XMin),XMax=Math.Max(c.XMax,second.XMax),
                YMin=Math.Min(c.YMin,second.YMin),YMax=Math.Max(c.YMax,second.YMax),
                DwellMs=p.Count>2?Seconds(p[2]):0,Actions=[]});
            state.Corner=null;state.Corner2=null;
            string protection=_settings.Enabled && _settings.ProtectRegions?$"已保护区域及外扩 {_settings.RegionProtectMargin} 格。":"区域保护未开启。";
            e.SendSuccessMessage($"区域 {id} 已建立。{protection}添加第一条动作：/工具 区域 指令 {IdArgument(id)} /rules");return;
        }
        if(which is "指令" or "添加" or "add" or "删除动作")
        {
            bool remove=which=="删除动作";
            if(p.Count<3 || (remove && p.Count!=3))throw new ArgumentException(remove
                ? "例如 /工具 区域 删除动作 门口 1，序号见 /工具 区域 查看 门口。"
                : "例如 /工具 区域 指令 门口 /rules，区域 ID 可从 /工具 区域 列表 获取。");
            var copy=ToolValidation.Snapshot(_settings);
            var region=(RegionBinding)Find(copy,"区域",p[1]);
            string view="/工具 区域 查看 "+IdArgument(region.Id);
            if(remove)
                region.Actions.RemoveAt(ActionIndex(p[2],region.Actions.Count,view));
            else
                AddAction(region,p,2);
            Save(copy);
            e.SendSuccessMessage($"已{(remove?"删除":"添加")}区域动作，现有 {region.Actions.Count} 条。用 {view} 核对。");return;
        }
        throw new ArgumentException($"未识别区域操作“{which}”。用 /工具 区域 查看选点、建立和添加指令示例。");
    }
    internal static (int XMin,int YMin,int XMax,int YMax) PointBox(ToolActor actor)
    {
        int x=(int)(actor.Player.Center.X/16),y=(int)(actor.Player.Bottom.Y/16);
        x=Math.Clamp(x,0,actor.Source.Main.maxTilesX-1);y=Math.Clamp(y,0,actor.Source.Main.maxTilesY-1);
        return (XMin:x,YMin:y,XMax:x,YMax:y);
    }
    /// <summary>默认取玩家实际占用的图格框（常见2×3）；可传2x3/3x3等尺寸，以脚底为中心向上取高。</summary>
    internal static (int XMin,int YMin,int XMax,int YMax) SelectionBox(ToolActor actor,string? size)
    {
        int left,top,right,bottom;
        if(string.IsNullOrWhiteSpace(size))
        {
            var p=actor.Player;
            left=(int)MathF.Floor(p.position.X/16f);
            right=(int)MathF.Floor((p.position.X+p.width-0.01f)/16f);
            top=(int)MathF.Floor(p.position.Y/16f);
            bottom=(int)MathF.Floor((p.position.Y+p.height-0.01f)/16f);
        }
        else
        {
            var parts=size.Split(['x','X'],StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length!=2)throw new ArgumentException("框选尺寸写成 2x3 或 3x3。");
            int width=Number(parts[0],1,64),height=Number(parts[1],1,64);
            int centerX=(int)(actor.Player.Center.X/16),feet=(int)(actor.Player.Bottom.Y/16);
            left=centerX-(width-1)/2;right=left+width-1;bottom=feet;top=feet-(height-1);
        }
        int maxX=actor.Source.Main.maxTilesX-1,maxY=actor.Source.Main.maxTilesY-1;
        left=Math.Clamp(left,0,maxX);right=Math.Clamp(right,0,maxX);
        top=Math.Clamp(top,0,maxY);bottom=Math.Clamp(bottom,0,maxY);
        if(right<left)(left,right)=(right,left);
        if(bottom<top)(top,bottom)=(bottom,top);
        return (XMin:left,YMin:top,XMax:right,YMax:bottom);
    }
    private void AddRegion(RegionBinding region)
    {
        var copy=ToolValidation.Snapshot(_settings);
        if(Bindings(copy,null).Any(b=>b.Id.Equals(region.Id,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("此 ID 已被占用，选点已保留。换一个名称重试，例如 /工具 区域 建立 门口2 3。");
        copy.Regions.Add(region);Save(copy);
    }
    private static int Number(string s,int min,int max)=>int.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)&&n>=min&&n<=max?n:throw new ArgumentException($"数值应为{min}～{max}。");
    private static int Seconds(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)&&d>=0&&d<=3600?(int)(d*1000):throw new ArgumentException("秒数应为0～3600。");
    private static PointBinding Draft(ToolPlayerState state,string cmd)=>state.SelectionUntil>=Environment.TickCount64&&state.Draft is { } d?d:throw new ArgumentException(cmd=="/工具"?"请先用 /工具 标牌 选择 或 /工具 开关 选择，再点击实体。":$"尚未选中或已超时。先用 {cmd} 选择，再点击实体。");

}
