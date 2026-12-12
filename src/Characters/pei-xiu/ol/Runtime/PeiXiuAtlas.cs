using static CardGame.Core.PeiXiuEffect;

namespace CardGame.Core;

// The city order matches the skill list. See docs/content/sources/ol-pei-xiu.md.
internal static class PeiXiuAtlas
{
    internal static IReadOnlyList<PeiXiuMap> Maps { get; } = Array.AsReadOnly<PeiXiuMap>(
    [
        new("司州", 13, [7, 9, 10, 12, 13, 14, 16, 17, 18, 21, 22, 23],
            [new(7, "闻喜", Move, 1, Suit.Club), new(10, "邯郸", Draw, 2),
             new(17, "弘农", Draw, 1), new(23, "温县", Move, 1, Suit.Heart)]),
        new("兖州", 18, [9, 12, 13, 14, 16, 17, 18, 19, 21, 22, 23, 24],
            [new(9, "泰山", Move, 3, Suit.Club), new(12, "鄄城", Draw, 2),
             new(21, "陈留", Move, 1, Suit.Spade), new(23, "任城", Recover, 1)]),
        new("青州", 17, [4, 6, 7, 9, 10, 11, 12, 13, 14, 17, 18, 22],
            [new(6, "乐安", Draw, 2), new(9, "东莱", Draw, 2),
             new(12, "临淄", Draw, 1), new(18, "北海", Move, 1, Suit.Diamond)]),
        new("冀州", 13, [7, 8, 9, 11, 12, 13, 14, 17, 18, 19, 20, 23],
            [new(9, "渤海", Draw, 2), new(11, "常山", Draw, 1),
             new(17, "巨鹿", Move, 1, Suit.Diamond), new(19, "平原", Recover, 1)]),
        new("豫州", 13, [6, 7, 8, 9, 11, 12, 13, 14, 15, 17, 18, 22],
            [new(6, "许昌", Move, 1, Suit.Spade), new(8, "沛县", Draw, 1),
             new(14, "谯县", Draw, 2), new(17, "汝南", Move, 3, Suit.Diamond)]),
        new("徐州", 13, [3, 8, 11, 12, 13, 17, 18, 19, 22, 23, 24, 25],
            [new(8, "琅琊", Draw, 1), new(11, "彭城", Draw, 2),
             new(19, "东海", Recover, 1), new(23, "广陵", Move, 1, Suit.Spade)]),
        new("荆州", 13, [6, 7, 8, 9, 11, 12, 13, 14, 17, 18, 19, 20],
            [new(9, "南阳", Recover, 1), new(11, "上庸", Draw, 2),
             new(17, "襄阳", Move, 1, Suit.Diamond), new(20, "江夏", Draw, 1)]),
        new("扬州", 14, [8, 9, 12, 13, 14, 15, 17, 18, 19, 20, 22, 23],
            [new(8, "寿春", Recover, 1), new(18, "合肥", Draw, 4),
             new(20, "居巢", Move, 1, Suit.Heart), new(22, "庐江", Move, 1, Suit.Diamond)]),
        new("秦州", 13, [2, 7, 8, 12, 13, 14, 15, 18, 19, 20, 22, 23],
            [new(12, "陇西", Move, 1, Suit.Spade), new(14, "天水", Draw, 1),
             new(22, "阴平", Draw, 2), new(20, "武都", Recover, 1)]),
        new("益州", 14, [3, 8, 12, 13, 14, 17, 18, 19, 20, 23, 24, 25],
            [new(8, "成都", Move, 2, Suit.Club), new(17, "临邛", Recover, 2),
             new(20, "牂牁", Draw, 1), new(23, "朱提", Draw, 1)]),
        new("梁州", 13, [3, 4, 7, 8, 9, 12, 13, 14, 18, 19, 20, 24],
            [new(4, "汉中", Move, 3, Suit.Club), new(8, "巴西", Draw, 1),
             new(12, "绵竹", Recover, 1), new(20, "涪陵", Draw, 2)]),
        new("雍州", 18, [1, 6, 7, 12, 14, 15, 17, 18, 19, 22, 23, 24],
            [new(7, "安定", Recover, 1), new(15, "冯翊", Draw, 2),
             new(17, "扶风", Draw, 1), new(24, "京兆", Move, 2, Suit.Heart)]),
        new("幽州", 21, [4, 9, 12, 13, 14, 16, 17, 19, 20, 21, 22, 25],
            [new(4, "玄菟", Draw, 1), new(12, "北平", Draw, 1),
             new(22, "范阳", Draw, 1), new(25, "带方", Draw, 2)]),
        new("并州", 24, [4, 8, 9, 10, 12, 13, 14, 17, 18, 19, 20, 24],
            [new(4, "雁门", Move, 2, Suit.Club), new(13, "九原", Draw, 1),
             new(17, "祁县", Draw, 1), new(20, "武乡", Draw, 1)]),
        new("凉州", 25, [1, 2, 3, 6, 7, 12, 13, 14, 17, 19, 20, 22, 25],
            [new(3, "居延", Move, 1, Suit.Heart), new(6, "敦煌", Draw, 3),
             new(12, "玉门", Move, 2, Suit.Diamond), new(14, "武威", Draw, 2)]),
        new("宁州", 6, [6, 11, 12, 13, 16, 17, 18, 19, 20, 22, 23, 24],
            [new(13, "滇池", Recover, 1), new(16, "哀牢", Draw, 3),
             new(19, "句町", Move, 2, Suit.Heart), new(22, "南涪", Recover, 1)])
    ]);
}
