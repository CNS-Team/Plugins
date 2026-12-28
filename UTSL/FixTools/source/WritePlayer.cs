using System.IO.Compression;
using LinqToDB;
using LinqToDB.Data;
using System.Reflection;
using System.Security.Cryptography;
using Terraria;
using Terraria.ID;
using Terraria.IO;
using TShockAPI;
using TShockAPI.DB;
using UnifierTSL;
using UnifierTSL.Servers;
using static FixTools.FixTools;
using static FixTools.Utils;

namespace FixTools;

internal class WritePlayer
{

    /// <summary>兼容寻址：取首个运行中的服务器上下文（与 ProgressControl 模块同源做法）</summary>
    private static ServerContext? Root => UnifiedServerCoordinator.Servers.FirstOrDefault(s => s != null && s.IsRunning);
    private static string now = string.Empty;  // 当前操作玩家时间
    public static readonly string AutoSaveDir = Path.Combine(MainPath, "自动备份存档"); // 自动备份角色路径
    public static readonly string SqlPath = Path.Combine(TShock.SavePath, "tshock.sqlite"); // 数据库路径
    public static readonly string WriteDir = Path.Combine(MainPath, "导出存档"); // 导出角色路径

    // 从恋恋那抄来的
    private class MyPlayer : TSPlayer
    {
        public MyPlayer() : base(string.Empty)
        {
            this.Account = new UserAccount();
        }

        public Player Player
        {
            get => this.TPlayer;
            set => typeof(TSPlayer).GetField("FakePlayer",
                                    BindingFlags.NonPublic |
                                    BindingFlags.Instance)!.
                                    SetValue(this, value);
        }
    }

    #region 导出所有玩家方法
    public static void ExportAll(TSPlayer plr, string Dir)
    {
        //对每个导出的文件夹做时间名称后缀
        now = "_" + FormatFileName(DateTime.Now.ToString());
        var autoSave = Dir == AutoSaveDir ? true : false;
        var state = autoSave ? "备份" : "导出";

        // 如果是自动备份且配置不显示消息，则不显示详细信息
        bool showMag = !autoSave || (autoSave && Config.ShowAutoSaveMsg);

        try
        {
            var all = new List<UserAccount>();
            using (var queryResult = TShock.DB.ExecuteReader("SELECT * FROM tsCharacter"))
            {
                var reader = queryResult.Reader!;
                while (reader.Read())
                {
                    int num = reader.GetInt32(reader.GetOrdinal("Account"));
                    UserAccount? user = TShock.UserAccounts.GetUserAccountByID(num);
                    if (user is not null)
                    {
                        all.Add(user);
                    }
                }
            }

            if (showMag)
                plr.SendMessage($"\n预计{state}数量：" + all.Count, color);

            if (all.Count < 1) return;

            string worldName = FormatFileName(Root?.Main.worldName ?? "");
            string exportDir = $"{Dir}/{worldName + now}";

            // 创建导出目录
            if (!Directory.Exists(exportDir))
                Directory.CreateDirectory(exportDir);

            List<string> yes = new();
            List<string> no = new();

            // 批量导出方法
            foreach (var one in all)
            {
                // 先检查该账号是否有玩家在线
                var online = TShock.Players.FirstOrDefault(p => p?.Account?.ID == one.ID);
                Player player;

                if (online != null)
                {
                    player = online.TPlayer; // 直接使用在线玩家数据
                }
                else
                {
                    player = NewPlayer(one); // 离线玩家才从数据库还原
                    if (player is null)
                    {
                        no.Add(one.Name);
                        continue;
                    }
                }

                if (Export(player, exportDir))
                    yes.Add(player.name);
                else
                    no.Add(player.name);
            }

            CopyWorld(exportDir, autoSave); // 复制世界文件

            // 备份数据库文件
            if (autoSave && Config.AutoSaveSqlite)
            {
                // 复制tshock.sqlite文件到备份目录的子目录中
                string sqlName = Path.GetFileName(SqlPath);
                if (File.Exists(SqlPath))
                {
                    string destSqlPath = Path.Combine(exportDir, sqlName);
                    File.Copy(SqlPath, destSqlPath, true);
                    if (showMag)
                        plr.SendMessage($"已{state}数据库文件:{sqlName}", color2);
                }
                else if (showMag)
                {
                    plr.SendMessage($"未发现 {sqlName}，当前数据库不是 SQLite，已跳过数据库文件备份。", color2);
                }
            }

            // 保存 TileSnapshot 地图快照
            if (autoSave && Config.SaveSnapshot)
            {
                WorldTile.SaveSnapshot(plr, showMag, worldName, exportDir);
            }

            string sourcePath = $"{Dir}/{worldName + now}";
            string destPath = $"{Dir}/{worldName + now}.zip";
            ZipFile.CreateFromDirectory(sourcePath, destPath, CompressionLevel.SmallestSize, false); //压缩打包
            Directory.Delete(sourcePath, true); // 删除文件夹

            if (showMag)
            {
                if (no.Count > 0)
                {
                    plr.SendMessage($"{state}失败:\n{string.Join(",", no)}", color);
                    plr.SendMessage($"请通知以上玩家重进服务器,退出一次确保数据正常", color2);
                }

                if (yes.Count > 0)
                    plr.SendMessage($"{state}成功:\n{string.Join(",", yes)}", color);

                plr.SendMessage($"已全部打包到:\n{Dir}", color);
                plr.SendMessage($"压缩包名称:{worldName + now}.zip", color2);
            }

            // 如果是自动备份且开启自动清理，触发清理
            if (autoSave && Config.AutoClean)
                CleanBackup(Dir);

        }
        catch (Exception ex)
        {
            plr.SendErrorMessage($"{state}存档错误");
            TShock.Log.ConsoleError(ex.ToString());
        }
    }
    #endregion

    #region 导出单个玩家存档
    public static void ExportPlayer(string name, TSPlayer plr, string Dir)
    {
        //对每个导出的文件夹做时间名称后缀
        now = "_" + FormatFileName(DateTime.Now.ToString());
        string worldName = FormatFileName(Root?.Main.worldName ?? "");
        string exportDir = $"{Dir}/{worldName + now}";

        //只导出一人或搜到的多人
        List<TSPlayer> list = FindPlayer(name);
        if (list.Count == 0)//查不到，开始模糊搜索
        {
            plr.SendInfoMessage("未找到在线玩家，尝试离线玩家数据");
            var users = TShock.UserAccounts.GetUserAccountsByName(name, true);
            if (users.Count == 1 || users.Count > 1 && users.Exists(x => x.Name == name))
            {
                if (users.Count > 1)
                {
                    users[0] = users.Find(x => x.Name == name)!;
                }

                Player? player = NewPlayer(users[0]);
                if (player is null)
                {
                    plr.SendErrorMessage("离线玩家 SSC 数据无法还原，已跳过导出。");
                    return;
                }

                if (Export(player, exportDir))
                {
                    CopyWorld(exportDir); // 复制世界文件
                    plr.SendMessage($"导出成功！目录:\n{exportDir}/{name}.plr", color);
                }
            }
            else if (users.Count == 0)
            {
                plr.SendInfoMessage("未找到该玩家的备份数据，可能该玩家从未登录过本服务器");
                return;
            }
            else if (users.Count > 1)
            {
                plr.SendInfoMessage("找到多个同名玩家，请输入更精确的名字或accID");
                return;
            }
        }
        else if (list.Count > 1)
        {
            plr.SendInfoMessage("找到多个同名玩家，请输入更精确的名字或accID");
        }
        else if (Export(list[0].TPlayer, exportDir))
        {
            CopyWorld(exportDir); // 复制世界文件
            plr.SendMessage($"导出成功！目录:\n{exportDir}/{list[0].Name}.plr", color);
        }
        else
        {
            plr.SendErrorMessage("导出失败，因输入错误");
        }
    }
    #endregion

    #region 创建新玩家
    private static Player? NewPlayer(UserAccount acc)
    {
        var p = new MyPlayer();
        p.Account.ID = acc.ID;
        typeof(TSPlayer).GetProperty("Index", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(p, byte.MaxValue - 1);
        var player = new Player
        {
            name = acc.Name
        };
        p.Player = player;

        var data = TShock.CharacterDB.GetPlayerData(p, acc.ID);
        if (data is null || !data.exists)
        {
            return null;
        }

        try
        {
            data.RestoreCharacter(p);
        }
        catch
        {
            return null;
        }

        return p.Player;
    }
    #endregion

    #region 导出plr文件
    public static bool Export(Player? player, string exportDir)
    {
        if (player is null) return false;

        var playerName = player.name;

        //移除不合法的字符
        playerName = FormatFileName(playerName);
        string worldname = Root?.Main.worldName ?? "";

        //移除不合法的字符
        worldname = FormatFileName(worldname);

        // 从PlayerFileData.CreateAndSave方法抄来的
        PlayerFileData data = new PlayerFileData();
        data.Metadata = FileMetadata.FromCurrentSettings(FileType.Player);
        data.Player = player;
        data._isCloudSave = false;
        FileData fileData = data;
        fileData._path = $"{exportDir}/{playerName}.plr";
        data.SetPlayTime(new TimeSpan(0)); // 不设置游玩时间,还得遍历所有玩家消耗服务器性能
        if (Root is { } favRoot)
            favRoot.Main.LocalFavoriteData.ClearEntry(favRoot, data);

        try
        {
            string path = data.Path;

            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            else
            {
                // 导出文件夹不存在,自动创建文件夹
                if (!Directory.Exists(exportDir))
                    Directory.CreateDirectory(exportDir);

                // 如果配置了版本号，则使用配置的版本号，否则使用最新版本号
                var GameVersion = Config.GameVersion == -1 ? GameVersionID.Latest : Config.GameVersion;
                if (GameVersion == -1)
                {
                    // 原版的保存角色存档方法
                    // 但会根据OTAPI写入最新版本号
                    Root?.Player.InternalSavePlayerFile(data);
                    return true;
                }
                else
                {
                    // 把InternalSavePlayerFile方法手抄出来,为了指定导出版本
                    using RijndaelManaged rijndaelManaged = new();
                    using Stream stream = new FileStream(path, FileMode.Create);
                    using CryptoStream cryptoStream = new CryptoStream(stream, rijndaelManaged.CreateEncryptor(Player.ENCRYPTION_KEY, Player.ENCRYPTION_KEY), CryptoStreamMode.Write);
                    using BinaryWriter binaryWriter = new BinaryWriter(cryptoStream);
                    binaryWriter.Write(GameVersion); // 修正：使用配置的版本号
                    data.Metadata.Write(binaryWriter);
                    Root?.Player.Serialize(data, player, binaryWriter);
                    binaryWriter.Flush();
                    cryptoStream.FlushFinalBlock();
                    stream.Flush();

                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            TShock.Log.ConsoleError("导出plr文件错误:\n" + ex.ToString());
            TShock.Log.ConsoleError($"名字：{playerName},路径：\n{data.Path}");
            return false;
        }
    }
    #endregion

    #region 复制世界文件方法
    private static void CopyWorld(string exportDir, bool autoSave = false)
    {
        // 如果是自动备份且配置为不保存世界，则跳过
        if (autoSave && !Config.AutoSaveWorld)
            return;

        // 复制世界文件
        string worldPath = Path.Combine(typeof(TShock).Assembly.Location, "world");
        if (Directory.Exists(worldPath))
        {
            string worldName = FormatFileName(Root?.Main.worldName ?? "");
            string[] worldFiles = Directory.GetFiles(worldPath, $"*.wld");
            foreach (string worldFile in worldFiles)
            {
                // 只复制第一个，或者使用特定逻辑确定要复制哪个
                string destFile = Path.Combine(exportDir, $"{Root?.Main.worldName}.wld");
                File.Copy(worldFile, destFile, true);
                break; // 只处理第一个文件
            }
        }
    }
    #endregion

    #region 自动清理备份方法
    private static void CleanBackup(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;

            // 获取所有备份文件
            var files = Directory.GetFiles(dir, "*.zip")
                                 .OrderBy(f => File.GetCreationTime(f))
                                 .ToList();

            int total = files.Count;
            int keep = Config.MaxBackup;

            // 如果文件数小于等于保留数量，不清理
            if (total <= keep) return;

            // 计算需要删除的数量
            int deleteCount = total - keep;

            // 删除最早的备份文件
            for (int i = 0; i < deleteCount; i++)
            {
                File.Delete(files[i]);
            }

            if (Config.ShowAutoSaveMsg)
                TShock.Log.ConsoleInfo($"已清理备份，删除{deleteCount}个，保留{keep}个");
        }
        catch (Exception ex)
        {
            TShock.Log.ConsoleError($"清理自动备份失败: {ex.Message}");
        }
    }
    #endregion
}
