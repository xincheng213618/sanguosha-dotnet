using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CardGame.Core;
using CardGame.Core.Campaigns;
using Catalog = CardGame.Content.Standard.StandardShanheCampaignCatalog;

namespace CardGame.Lan.Shanhe;

/// <summary>
/// Single actor session owned by a server-side player directory. Only a committed expedition journal
/// survives eviction. In-flight battles and market purchases stay in the live engine until a win.
/// The endpoint serializes access for this directory, including reads and imports.
/// </summary>
public sealed partial class ShanhePlayer
{
    private readonly FileShanheCampaignSaveStore _saves;
    private readonly FileShanheCodexStore _books;
    private readonly IGameExceptionReportStore? _reports;
    private ShanheCodexProfile _profile;
    private ShanheCampaignSession? _journey;
    private int _difficulty;
    private Guid _version = Guid.NewGuid();
    private DateTimeOffset? _savedAt;
    private string? _saveIssue;
    private string? _codexIssue;
    private bool _settlementPending;

    public ShanhePlayer(string playerRoot, IGameExceptionReportStore? reports = null)
    {
        _reports = reports;
        var saves = Path.Combine(Path.GetFullPath(playerRoot), "Saves");
        _saves = new(saves);
        _books = new(saves);
        try
        {
            _profile = ShanheCodexLoadouts.EnsurePlans(_books.Exists ? _books.Read() : new());
        }
        catch (Exception error) when (InvalidFile(error))
        {
            _profile = ShanheCodexLoadouts.EnsurePlans(new());
            _codexIssue = "山河册读取失败，原件已保留。请导出备份，再导入有效的山河册。";
        }
        if (_saves.Exists)
        {
            try { _savedAt = _saves.Read().SavedAtUtc; }
            catch (Exception error) when (InvalidFile(error)) { _saveIssue = "存档格式无法读取，原件已保留。"; }
        }
    }

    private static bool InvalidFile(Exception error) => error is IOException or UnauthorizedAccessException or
        InvalidDataException or InvalidOperationException or ArgumentException or JsonException or NotSupportedException or OverflowException;

    private void Verify(Guid version)
    {
        if (version != _version) throw new RoomException("进度已变化，请同步后再操作。", 409);
    }

    public object Act(ShanheInput request)
    {
        Verify(request.Version);
        if (_settlementPending && request.Operation is not ("settle" or "dismiss"))
            throw new RoomException("上次结算未完成，请先重试结算。");
        GameSnapshot? battle = null;
        switch (request.Operation)
        {
            case "start": Start(request); break;
            case "resume": Resume(); break;
            case "settle": Settle(); break;
            case "unlock": case "equip": case "remove":
            case "plan-select": case "plan-create": case "plan-rename": case "plan-delete":
                UpdateBook(request); break;
            case "begin": battle = BeginBattle(); break;
            case "save":
                if (_journey is null || _battle?.State.Status == EngineStatus.Completed)
                    throw new RoomException("当前没有可保存的征程。");
                Commit(_journey, _difficulty);
                break;
            case "end":
                if (_journey is null || _battle?.State.Status == EngineStatus.Completed)
                    throw new RoomException("请先确认本场战果。");
                // Keep the board alive until the terminal command is durable.
                Apply(new EndShanheExpeditionCommand(_journey.Revision));
                ResetBattle();
                break;
            case "dismiss":
                if (_battle?.State.Status != EngineStatus.Completed) throw new RoomException("战斗尚未结束。");
                FinishBattle();
                ResetBattle();
                break;
            case "retreat":
                if (_battle is null || _battle.State.Status == EngineStatus.Completed)
                    throw new RoomException("当前没有可退出的战斗。");
                Commit(_journey!, _difficulty);
                ResetBattle();
                break;
            case "input": case "bot": case "buy" when _battle is not null: case "refresh" when _battle is not null:
                battle = Play(request); break;
            default: Travel(request); break;
        }
        _version = Guid.NewGuid();
        return battle is null ? View() : Project(battle);
    }

    private void Start(ShanheInput input)
    {
        if (_battle is not null) throw new RoomException("请先离开当前战斗。");
        if (_saves.Exists && !input.Overwrite) throw new RoomException("已有征程，开始新征程前请确认替换。");
        if (_codexIssue is not null) throw new RoomException(_codexIssue);
        var definition = ShanheCatalog.Definition(input.Edition, input.Difficulty);
        if (input.Rank is < 1 or > 5 || input.Id is null || !definition.PlayerGeneralIds.Contains(input.Id))
            throw new RoomException("出征武将或阶级无效。");
        var known = definition.Rewards.Select(reward => reward.Id).ToHashSet(StringComparer.Ordinal);
        var unlocked = _profile.UnlockedRewardIds.Concat(Catalog.GetDefaultCodexUnlockedRewardIds(definition)).ToArray();
        var options = new ShanheCampaignOptions(RandomNumberGenerator.GetInt32(1, int.MaxValue), input.Id)
        {
            ExpeditionId = Guid.NewGuid().ToString("N"),
            PlayerRank = input.Rank == 1 ? null : input.Rank,
            SourceDifficultyId = definition.SourceDifficultyId,
            PreferSourceOrdinaryEncounters = definition.SourceDifficultyId is not null,
            UseSourceSceneCityBindings = definition.SourceDifficultyId is not null,
            UseBalancedJourneyRewards = true, UseCodexRewardPool = true,
            PersistentMarket = input.Edition is Catalog.Returning2026EditionId or Catalog.Source2026EditionId,
            UnlockedRewardIds = ShanheCodexTree.ResolveUnlockedRewardIds(unlocked, known),
            EquippedTacticIds = _profile.EquippedTacticIds.OfType<string>().Where(known.Contains).ToArray()
        };
        var journey = ShanheCampaignSession.Create(definition, options, Catalog.CreateBattleRegistry);
        Commit(journey, input.Difficulty);
    }

    private static ShanheCampaignSession Restore(ShanheCampaignSaveFile save) =>
        ShanheCampaignSession.Restore(save.Campaign, Catalog.CreateDefinitionForCheckpoint(save.Campaign, save.Difficulty),
            Catalog.CreateBattleRegistry);

    private void Resume()
    {
        if (_journey is not null) return;
        if (!_saves.Exists) throw new RoomException("没有可继续的征程。");
        var save = _saves.Read();
        var journey = Restore(save);
        if (Upgrade(journey)) Commit(journey, save.Difficulty);
        else
        {
            _journey = journey;
            _difficulty = save.Difficulty;
            Settle();
        }
    }

    private static bool Upgrade(ShanheCampaignSession journey) =>
        !journey.HasBalancedJourneyRewards && journey.Snapshot.Phase is ShanheCampaignPhase.Map or ShanheCampaignPhase.NodeChoice
        && journey.PendingBattleSetup is null && journey.Submit(new EnableShanheBalancedRewardsCommand(journey.Revision)).Accepted;

    private void Travel(ShanheInput input)
    {
        if (_battle is not null || _journey is not { } journey) throw new RoomException("请先返回征程。");
        var revision = journey.Revision;
        var id = input.Id ?? "";
        Apply(input.Operation switch
        {
            "move" => new MoveShanheNodeCommand(id, revision),
            "choice" => new ChooseShanheNodeOptionCommand(id, input.Replace, revision),
            "reward" => new ChooseShanheRewardCommand(id, input.Replace, revision),
            "category" when Enum.TryParse<ShanheRewardCategory>(id, out var category) && Enum.IsDefined(category)
                => new ChooseShanheRewardCategoryCommand(category, revision),
            "opening" => new ChooseShanheOpeningSkillCommand(id, revision),
            "boss" => new ChooseShanheBossRewardCommand(input.Group ?? "", id, input.Replace, revision),
            "confirm" => new ConfirmShanheBossRewardCommand(revision),
            "skip" => new SkipShanheRewardCommand(revision) { GroupId = input.Group },
            "buy" => new Core.Campaigns.BuyShanheMarketItemCommand(id, input.Replace, revision),
            "refresh" => new RefreshShanheShopCommand(revision),
            _ => throw new RoomException("不支持的山河图操作。")
        });
    }

    private void Apply(ShanheCampaignCommand command)
    {
        var journey = _journey!;
        var previous = journey.CreateCheckpoint();
        CommitAccepted(previous, journey.Submit(command));
    }

    private void CommitAccepted(ShanheCampaignCheckpoint previous, ShanheCampaignResult result)
    {
        if (!result.Accepted) throw new RoomException(result.Error ?? "当前选择已失效。");
        try
        {
            Upgrade(_journey!);
            Commit(_journey!, _difficulty);
        }
        catch
        {
            _journey = ShanheCampaignSession.Restore(previous, _journey!.Definition, Catalog.CreateBattleRegistry);
            throw;
        }
    }

    private void Commit(ShanheCampaignSession journey, int difficulty)
    {
        var now = DateTimeOffset.UtcNow;
        _saves.Write(new(ShanheCampaignSaveFile.CurrentFormatVersion, now, difficulty, journey.CreateCheckpoint()));
        _journey = journey;
        _savedAt = now;
        _difficulty = difficulty;
        _saveIssue = null;
        Settle();
    }

    private void Settle()
    {
        if (_journey is not { } journey) return;
        _settlementPending = ShanheGuideTaskSettlement.HasPending(_profile, journey, _difficulty, ShanheCatalog.Tiers);
        if (!_settlementPending || _codexIssue is not null) return;
        var name = GeneralName(journey.Snapshot.PlayerGeneralId);
        if (!ShanheGuideTaskSettlement.TryPrepareCombined(_profile, journey, _difficulty, ShanheCatalog.Tiers, out var next, name)) return;
        try
        {
            SaveBook(next);
            _settlementPending = false;
        }
        catch (Exception error) when (InvalidFile(error))
        {
            // The journal is durable. Keep the old ledger intact and allow retry with this same expedition id.
        }
    }

    private void SaveBook(ShanheCodexProfile next)
    {
        _books.Write(next);
        _profile = next;
        _codexIssue = null;
    }

    private void UpdateBook(ShanheInput input)
    {
        if (_battle is not null) throw new RoomException("请先离开当前战斗。");
        if (_codexIssue is not null) throw new RoomException(_codexIssue);
        var id = input.Id ?? "";
        var name = input.Name?.Trim() ?? "";
        try
        {
            SaveBook(input.Operation switch
            {
                "plan-select" => ShanheCodexLoadouts.Select(_profile, id),
                "plan-create" => ShanheCodexLoadouts.Create(_profile, name, input.Copy),
                "plan-rename" => ShanheCodexLoadouts.Rename(_profile, id, name),
                "plan-delete" => ShanheCodexLoadouts.Delete(_profile, id),
                _ => Research(input)
            });
        }
        catch (ArgumentException) { throw new RoomException("方案名称或选择无效。"); }
    }

    private ShanheCodexProfile Research(ShanheInput input)
    {
        var slots = _profile.EquippedTacticIds.ToArray();
        if (input.Operation == "remove" && input.Slot is >= 0 and < 6)
        {
            slots[input.Slot] = null;
            return ShanheCodexLoadouts.UpdateActiveSlots(_profile, slots);
        }
        if (!int.TryParse(input.Id, out var number) || ShanheCodexTree.Entries.FirstOrDefault(e => e.Id == number) is not { } entry)
            throw new RoomException("图鉴条目不存在。");
        var definition = ShanheCatalog.Definition(input.Edition, input.Difficulty);
        var known = definition.Rewards.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        if (ShanheCodexTree.RuntimeRewardId(number) is not { } reward || !known.Contains(reward))
            throw new RoomException("此篇章暂未开放该条目。");
        var key = ShanheCodexTree.Key(number);
        var unlocked = _profile.UnlockedRewardIds;
        var researched = unlocked.Contains(key);
        var books = _profile.Books;
        if (input.Operation == "unlock" && !researched)
        {
            var path = ShanheCodexTree.RequiredPath(number, unlocked);
            books = checked(books - path.Sum(node => node.Cost));
            if (books < 0) throw new RoomException("图册不足。");
            unlocked = unlocked.Concat(path.Select(n => ShanheCodexTree.Key(n.Id))).Distinct().ToArray();
        }
        else if (input.Operation == "equip" && researched && ShanheCatalog.CanEquip(entry, input.Slot) && !slots.Contains(reward))
            slots[input.Slot] = reward;
        else throw new RoomException("尚未研习、已装备或该战法不符合槽位品质。");
        var runtime = ShanheCodexTree.ResolveUnlockedRewardIds(unlocked, known);
        var next = _profile with { Books = books, UnlockedRewardIds = unlocked.Concat(runtime).Distinct().ToArray() };
        return ShanheCodexLoadouts.UpdateActiveSlots(next, slots);
    }

    public byte[] Export(string kind)
    {
        var (file, limit) = kind switch
        {
            "campaign" => (_saves.PathName, 32L * 1024 * 1024),
            "codex" => (_books.PathName, 2L * 1024 * 1024),
            _ => throw new RoomException("无效的导出类型。")
        };
        if (!File.Exists(file)) throw new RoomException("尚未保存此进度。", 404);
        if (new FileInfo(file).Length > limit) throw new RoomException("存档超过导出限制。");
        return File.ReadAllBytes(file);
    }

    public object Import(Guid version, string kind, string json)
    {
        Verify(version);
        if (_battle is not null || _settlementPending && kind != "codex") throw new RoomException("请先结束战斗并完成结算。");
        if (kind == "campaign" && Encoding.UTF8.GetByteCount(json) <= 32 * 1024 * 1024)
        {
            var save = FileShanheCampaignSaveStore.Deserialize(json);
            var journey = Restore(save);
            Upgrade(journey);
            Commit(journey, save.Difficulty);
        }
        else if (kind == "codex" && Encoding.UTF8.GetByteCount(json) <= 2 * 1024 * 1024)
        {
            SaveBook(ShanheCodexLoadouts.EnsurePlans(FileShanheCodexStore.Decode(json)));
            Settle();
        }
        else throw new RoomException("文件类型或大小不匹配。");
        _version = Guid.NewGuid();
        return View();
    }
}
