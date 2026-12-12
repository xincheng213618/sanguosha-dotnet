using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlPeiXiuMapChecks
{
    private static PeiXiuMap Map(string name) => PeiXiuAtlas.Maps.Single(map => map.Name == name);

    internal static void Atlas()
    {
        var maps = PeiXiuAtlas.Maps;
        Require(maps.Count == 16, "Jinlan has sixteen provinces.");
        foreach (var map in maps)
        {
            Require(map.Roads.Count == (map.Name == "凉州" ? 13 : 12) &&
                map.Roads.Distinct().Count() == map.Roads.Count && map.Roads.All(cell => cell is >= 1 and <= 25) &&
                map.Roads.Contains(map.Start) && map.Cities.Count == 4 &&
                map.Cities.All(city => city.Cell != map.Start && map.Roads.Contains(city.Cell)),
                $"{map.Name}: the start and four cities belong to a five-by-five grid.");
        }

        var cities = maps.SelectMany(map => map.Cities).ToArray();
        Require(cities.Select(city => city.Name).Distinct().Count() == 64 &&
            cities.All(city => city.Amount > 0 && (city.Effect == PeiXiuEffect.Move) == (city.Direction != Suit.None)),
            "Each city has a distinct skill and only movement has a direction.");
        CheckEffect(PeiXiuEffect.Draw, 33, 53);
        CheckEffect(PeiXiuEffect.Recover, 11, 12);
        CheckEffect(PeiXiuEffect.Move, 20, 31);

        void CheckEffect(PeiXiuEffect effect, int count, int total)
        {
            var matching = cities.Where(city => city.Effect == effect).ToArray();
            Require(matching.Length == count && matching.Sum(city => city.Amount) == total,
                $"{effect}: expected {count} cities for a total of {total}.");
        }
    }

    internal static void Routes() => EachRoute(Check);

    internal static void EachRoute(Action<string, int, string, int[], string, int[], int[][]> Check)
    {
        // Province, start, cities in wiki order, cell numbers, shortest route, stops, newly lit cells per slide.
        Check("司州", 13, "闻喜邯郸弘农温县", [7, 10, 17, 23], "↓↑→↑→",
            [22, 12, 14, 9, 10], [[23], [17, 7], [], [], [10]]);
        Check("兖州", 18, "泰山鄄城陈留任城", [9, 12, 21, 23], "→↑←↑",
            [19, 24, 22, 12], [[], [9], [23, 21], [12]]);
        Check("青州", 17, "乐安东莱临淄北海", [6, 9, 12, 18], "→←↑↓→↑",
            [13, 11, 6, 11, 14, 4], [[18], [12], [6], [], [], [9]]);
        Check("冀州", 13, "渤海常山巨鹿平原", [9, 11, 17, 19], "←→↑↓←",
            [11, 14, 9, 19, 12], [[11], [], [9], [19], [17]]);
        Check("豫州", 13, "许昌沛县谯县汝南", [6, 8, 14, 17], "↓←←→↓",
            [18, 7, 7, 9, 14], [[], [17], [6], [8], [14]]);
        Check("徐州", 13, "琅琊彭城东海广陵", [8, 11, 19, 23], "←→↑↓↑",
            [11, 13, 3, 24, 19], [[11], [], [8], [23], [19]]);
        Check("荆州", 13, "南阳上庸襄阳江夏", [9, 11, 17, 20], "↓→←←→↑",
            [18, 20, 12, 11, 14, 9], [[], [20], [17], [11], [], [9]]);
        Check("扬州", 14, "寿春合肥居巢庐江", [8, 18, 20, 22], "←↓→↑←",
            [12, 17, 19, 9, 8], [[], [22], [18, 20], [], [8]]);
        Check("秦州", 13, "陇西天水阴平武都", [12, 14, 22, 20], "←→↓←↓←",
            [13, 15, 20, 18, 23, 22], [[12], [14], [20], [], [], [22]]);
        Check("益州", 14, "成都临邛牂牁朱提", [8, 17, 20, 23], "←↓→↓←↑",
            [12, 17, 20, 25, 23, 13], [[], [17], [20], [], [23], [8]]);
        Check("梁州", 13, "汉中巴西绵竹涪陵", [4, 8, 12, 20], "←↑→↑→",
            [12, 7, 9, 19, 20], [[12], [], [8], [4], [20]]);
        Check("雍州", 18, "安定冯翊扶风京兆", [7, 15, 17, 24], "→↑→←↓↑",
            [19, 14, 15, 14, 22, 7], [[], [], [15], [], [24], [17, 7]]);
        Check("幽州", 21, "玄菟北平范阳带方", [4, 12, 22, 25], "→↑→↑↓→↓",
            [22, 12, 14, 4, 19, 20, 25], [[22], [12], [], [4], [], [], [25]]);
        Check("并州", 24, "雁门九原祁县武乡", [4, 13, 17, 20], "↑←↓→",
            [14, 12, 17, 20], [[4], [13], [17], [20]]);
        Check("凉州", 25, "居延敦煌玉门武威", [3, 6, 12, 14], "↑←↑←→←↓",
            [20, 19, 14, 2, 2, 1, 6], [[], [], [14], [12], [3], [], [6]]);
        Check("宁州", 6, "滇池哀牢句町南涪", [13, 16, 19, 22], "↓→↑↓←",
            [16, 18, 13, 23, 22], [[16], [19], [13], [], [22]]);
    }

    internal static Suit Direction(char arrow) => arrow switch
    {
        '←' => Suit.Heart, '↑' => Suit.Diamond, '→' => Suit.Spade, '↓' => Suit.Club,
        _ => throw new InvalidOperationException(arrow.ToString())
    };

    private static void Check(string name, int start, string names, int[] cells, string route, int[] stops, int[][] lit)
    {
        var map = Map(name);
        Require(map.Start == start && string.Concat(map.Cities.Select(city => city.Name)) == names &&
            map.Cities.Select(city => city.Cell).SequenceEqual(cells), $"{name}: start and city skill order.");
        var position = start;
        var visited = 0;
        for (var i = 0; i < route.Length; i++)
        {
            var suit = Direction(route[i]);
            var step = map.Trace(position, visited, suit)
                ?? throw new InvalidOperationException($"{name}: unexpected wall at {position} going {route[i]}.");
            foreach (var cell in lit[i])
                visited |= 1 << Array.IndexOf(cells, cell);
            Require(step.End == stops[i] && step.Visited == visited && step.Complete == (i == route.Length - 1) &&
                step.NewCities.Select(city => city.Cell).SequenceEqual(lit[i]),
                $"{name}: {route[..(i + 1)]} should end at {stops[i]} with mask {visited}.");
            position = step.End;
        }
        Require(visited == 15, $"{name}: the route visits all four cities.");
    }

    internal static void Edges()
    {
        var qin = Map("秦州");
        Require(qin.Trace(13, 0, Suit.Heart) is { End: 13, Visited: 1, NewCities.Count: 1 } &&
            qin.Trace(13, 1, Suit.Heart) is { End: 12, Visited: 1, NewCities.Count: 0 },
            "Longxi can return the first slide to its start but never pushes twice.");
        Require(qin.Trace(13, 0, Suit.None) is null && qin.Trace(22, 15, Suit.Spade) is null,
            "A suitless card and a completed map cannot start a new slide.");
        var qing = Map("青州");
        Require(qing.Trace(10, 2, Suit.Spade) is null && qing.Trace(11, 12, Suit.Heart) is null &&
            qing.Trace(7, 1, Suit.Spade) is null,
            "Roads at 10 and 11 cannot wrap across rows, and the gap at 8 blocks passage to 9.");
    }
}
