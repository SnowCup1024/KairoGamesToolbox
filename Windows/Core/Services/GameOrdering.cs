using KairosoftGameToolbox.Models;

namespace KairosoftGameToolbox.Services;

public enum GameSectionKind
{
    Installed,
    NotInstalled,
    NotOwnedOrUnknown,
}

public enum GameSortOrder
{
    PinyinAscending = 0,
    PinyinDescending = 1,
    EnglishAscending = 2,
    EnglishDescending = 3,
    ReleaseDateAscending = 4,
    ReleaseDateDescending = 5,
}

public sealed record GameSection(
    GameSectionKind Kind,
    string Title,
    IReadOnlyList<KairoGame> Games);

/// <summary>
/// 游戏库分区与排序：已安装 → 未安装但已拥有 → 未拥有或状态未知。
/// 已安装游戏按最近游玩排序，其余分区使用用户选择的排序。
/// </summary>
public static class GameOrdering
{
    public const GameSortOrder DefaultOrder = GameSortOrder.ReleaseDateDescending;

    public static List<GameSection> GroupAndOrder(IEnumerable<KairoGame> games, GameSortOrder order = DefaultOrder)
    {
        var source = games.ToList();

        return new List<GameSection>
        {
            new(
                GameSectionKind.Installed,
                "已安装",
                source.Where(g => g.IsInstalled)
                    .OrderByDescending(g => Math.Max(0, Math.Max(g.LastPlayedUnix ?? 0, g.Stats?.LastPlayedUnix ?? 0)))
                    .ThenBy(g => g.SortName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(g => g.AppId)
                    .ToList()),
            new(
                GameSectionKind.NotInstalled,
                "未安装",
                OrderUninstalled(source.Where(g => !g.IsInstalled && g.Ownership == OwnershipStatus.Owned), order)),
            new(
                GameSectionKind.NotOwnedOrUnknown,
                "未拥有或状态未知",
                OrderUninstalled(source.Where(g => !g.IsInstalled && g.Ownership != OwnershipStatus.Owned), order)),
        }
        .Where(section => section.Games.Count > 0)
        .ToList();
    }

    /// <summary>返回按分区顺序展开的扁平结果。</summary>
    public static List<KairoGame> Order(IEnumerable<KairoGame> games, GameSortOrder order = DefaultOrder)
        => GroupAndOrder(games, order).SelectMany(section => section.Games).ToList();

    private static List<KairoGame> OrderUninstalled(IEnumerable<KairoGame> games, GameSortOrder order)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var sorted = order switch
        {
            GameSortOrder.PinyinAscending => games.OrderBy(PinyinInitials, comparer)
                .ThenBy(PinyinOrEnglish, comparer),
            GameSortOrder.PinyinDescending => games.OrderByDescending(PinyinInitials, comparer)
                .ThenByDescending(PinyinOrEnglish, comparer),
            GameSortOrder.EnglishAscending => games.OrderBy(g => g.SortName, comparer),
            GameSortOrder.EnglishDescending => games.OrderByDescending(g => g.SortName, comparer),
            GameSortOrder.ReleaseDateAscending => games.OrderBy(g => g.SteamReleaseDate == null)
                .ThenBy(g => g.SteamReleaseDate)
                .ThenBy(g => g.SortName, comparer),
            _ => games.OrderByDescending(g => g.SteamReleaseDate)
                .ThenBy(g => g.SortName, comparer),
        };
        return sorted.ThenBy(g => g.AppId).ToList();
    }

    private static string PinyinInitials(KairoGame game)
        => string.IsNullOrWhiteSpace(game.PinyinName) ? game.SortName
            : string.Concat(game.PinyinName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(syllable => syllable[0]));

    private static string PinyinOrEnglish(KairoGame game)
        => string.IsNullOrWhiteSpace(game.PinyinName) ? game.SortName : game.PinyinName;
}
