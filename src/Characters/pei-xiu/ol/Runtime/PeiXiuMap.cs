namespace CardGame.Core;

internal enum PeiXiuEffect { Draw, Recover, Move }

internal sealed record PeiXiuCity(int Cell, string Name, string SkillId, PeiXiuEffect Effect, int Amount, Suit Direction = Suit.None);

internal sealed record PeiXiuRoute(int End, int Visited, IReadOnlyList<PeiXiuCity> NewCities)
{
    internal bool Complete => Visited == PeiXiuMap.AllCities;
}

internal sealed class PeiXiuMap
{
    internal const int AllCities = 0b1111;
    internal string Name { get; }
    internal string SkillId { get; }
    internal int Start { get; }
    internal IReadOnlyList<int> Roads { get; }
    internal IReadOnlyList<PeiXiuCity> Cities { get; }

    // Cell numbers run from 1 to 25, left to right and top to bottom.
    // Bits in Visited refer to the stable city order, not cell number.
    internal PeiXiuMap(string name, string skillId, int start, int[] roads, PeiXiuCity[] cities)
    {
        if (roads.Any(cell => cell is < 1 or > 25) || roads.Distinct().Count() != roads.Length ||
            !roads.Contains(start) || cities.Length != 4 || cities.Select(c => c.Cell).Distinct().Count() != 4 ||
            cities.Any(c => !roads.Contains(c.Cell) || c.Cell == start || c.Amount <= 0 ||
                !Enum.IsDefined(c.Effect) || !Enum.IsDefined(c.Direction) ||
                (c.Effect == PeiXiuEffect.Move) != (c.Direction != Suit.None)))
            throw new ArgumentException($"Invalid roads or cities in {name}.");
        Name = name;
        SkillId = skillId;
        Start = start;
        Roads = Array.AsReadOnly(roads);
        Cities = Array.AsReadOnly(cities);
    }

    // A use may cross several cities. Freeze their order before the first
    // draw/recovery child, even if the final square equals the initial one.
    internal PeiXiuRoute? Trace(int position, int visited, Suit suit)
    {
        if (!Roads.Contains(position) || (visited & ~AllCities) != 0)
            throw new ArgumentException("Invalid position or visited cities.");
        if (visited == AllCities || suit == Suit.None) return null;

        List<PeiXiuCity> crossed = [];
        bool Step(Suit direction)
        {
            int next = direction switch
            {
                Suit.Spade => position % 5 == 0 ? 0 : position + 1,
                Suit.Heart => position % 5 == 1 ? 0 : position - 1,
                Suit.Club => position + 5,
                Suit.Diamond => position - 5,
                _ => throw new ArgumentOutOfRangeException(nameof(direction))
            };
            if (!Roads.Contains(next)) return false;
            position = next;
            for (var i = 0; i < Cities.Count; i++)
            {
                if (Cities[i].Cell != next || (visited & (1 << i)) != 0) continue;
                visited |= 1 << i;
                crossed.Add(Cities[i]);
            }
            return true;
        }

        if (!Step(suit)) return null;
        while (Step(suit)) { }
        // An arrow deflects the route from its endpoint, not from the arrow.
        if (crossed.FirstOrDefault(city => city.Effect == PeiXiuEffect.Move) is { } arrow)
            for (var i = 0; i < arrow.Amount; i++)
                if (!Step(arrow.Direction)) break;
        return new(position, visited, crossed.AsReadOnly());
    }
}
