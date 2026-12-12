using static CardGame.Core.PeiXiuEffect;

namespace CardGame.Core;

// The city order matches the skill list. See docs/content/sources/ol-pei-xiu.md.
internal static class PeiXiuAtlas
{
    internal static IReadOnlyList<PeiXiuMap> Maps { get; } = Array.AsReadOnly<PeiXiuMap>(
    [
        new("司州", "ol:map-sizhou", 13, [7, 9, 10, 12, 13, 14, 16, 17, 18, 21, 22, 23],
            [new(7, "闻喜", "ol:map-wenxi", Move, 1, Suit.Club), new(10, "邯郸", "ol:map-handan", Draw, 2),
             new(17, "弘农", "ol:map-hongnong", Draw, 1), new(23, "温县", "ol:map-wenxian", Move, 1, Suit.Heart)]),
        new("兖州", "ol:map-yanzhou", 18, [9, 12, 13, 14, 16, 17, 18, 19, 21, 22, 23, 24],
            [new(9, "泰山", "ol:map-taishan", Move, 3, Suit.Club), new(12, "鄄城", "ol:map-juancheng", Draw, 2),
             new(21, "陈留", "ol:map-chenliu", Move, 1, Suit.Spade), new(23, "任城", "ol:map-rencheng", Recover, 1)]),
        new("青州", "ol:map-qingzhou", 17, [4, 6, 7, 9, 10, 11, 12, 13, 14, 17, 18, 22],
            [new(6, "乐安", "ol:map-lean", Draw, 2), new(9, "东莱", "ol:map-donglai", Draw, 2),
             new(12, "临淄", "ol:map-linzi", Draw, 1), new(18, "北海", "ol:map-beihai", Move, 1, Suit.Diamond)]),
        new("冀州", "ol:map-jizhou", 13, [7, 8, 9, 11, 12, 13, 14, 17, 18, 19, 20, 23],
            [new(9, "渤海", "ol:map-bohai", Draw, 2), new(11, "常山", "ol:map-changshan", Draw, 1),
             new(17, "巨鹿", "ol:map-julu", Move, 1, Suit.Diamond), new(19, "平原", "ol:map-pingyuan", Recover, 1)]),
        new("豫州", "ol:map-yuzhou", 13, [6, 7, 8, 9, 11, 12, 13, 14, 15, 17, 18, 22],
            [new(6, "许昌", "ol:map-xuchang", Move, 1, Suit.Spade), new(8, "沛县", "ol:map-peixian", Draw, 1),
             new(14, "谯县", "ol:map-qiaoxian", Draw, 2), new(17, "汝南", "ol:map-runan", Move, 3, Suit.Diamond)]),
        new("徐州", "ol:map-xuzhou", 13, [3, 8, 11, 12, 13, 17, 18, 19, 22, 23, 24, 25],
            [new(8, "琅琊", "ol:map-langya", Draw, 1), new(11, "彭城", "ol:map-pengcheng", Draw, 2),
             new(19, "东海", "ol:map-donghai", Recover, 1), new(23, "广陵", "ol:map-guangling", Move, 1, Suit.Spade)]),
        new("荆州", "ol:map-jingzhou", 13, [6, 7, 8, 9, 11, 12, 13, 14, 17, 18, 19, 20],
            [new(9, "南阳", "ol:map-nanyang", Recover, 1), new(11, "上庸", "ol:map-shangyong", Draw, 2),
             new(17, "襄阳", "ol:map-xiangyang", Move, 1, Suit.Diamond), new(20, "江夏", "ol:map-jiangxia", Draw, 1)]),
        new("扬州", "ol:map-yangzhou", 14, [8, 9, 12, 13, 14, 15, 17, 18, 19, 20, 22, 23],
            [new(8, "寿春", "ol:map-shouchun", Recover, 1), new(18, "合肥", "ol:map-hefei", Draw, 4),
             new(20, "居巢", "ol:map-juchao", Move, 1, Suit.Heart), new(22, "庐江", "ol:map-lujiang", Move, 1, Suit.Diamond)]),
        new("秦州", "ol:map-qinzhou", 13, [2, 7, 8, 12, 13, 14, 15, 18, 19, 20, 22, 23],
            [new(12, "陇西", "ol:map-longxi", Move, 1, Suit.Spade), new(14, "天水", "ol:map-tianshui", Draw, 1),
             new(22, "阴平", "ol:map-yinping", Draw, 2), new(20, "武都", "ol:map-wudu", Recover, 1)]),
        new("益州", "ol:map-yizhou", 14, [3, 8, 12, 13, 14, 17, 18, 19, 20, 23, 24, 25],
            [new(8, "成都", "ol:map-chengdu", Move, 2, Suit.Club), new(17, "临邛", "ol:map-linqiong", Recover, 2),
             new(20, "牂牁", "ol:map-zangke", Draw, 1), new(23, "朱提", "ol:map-zhuti", Draw, 1)]),
        new("梁州", "ol:map-liangzhou", 13, [3, 4, 7, 8, 9, 12, 13, 14, 18, 19, 20, 24],
            [new(4, "汉中", "ol:map-hanzhong", Move, 3, Suit.Club), new(8, "巴西", "ol:map-baxi", Draw, 1),
             new(12, "绵竹", "ol:map-mianzhu", Recover, 1), new(20, "涪陵", "ol:map-fuling", Draw, 2)]),
        new("雍州", "ol:map-yongzhou", 18, [1, 6, 7, 12, 14, 15, 17, 18, 19, 22, 23, 24],
            [new(7, "安定", "ol:map-anding", Recover, 1), new(15, "冯翊", "ol:map-fengyi", Draw, 2),
             new(17, "扶风", "ol:map-fufeng", Draw, 1), new(24, "京兆", "ol:map-jingzhao", Move, 2, Suit.Heart)]),
        new("幽州", "ol:map-youzhou", 21, [4, 9, 12, 13, 14, 16, 17, 19, 20, 21, 22, 25],
            [new(4, "玄菟", "ol:map-xuantu", Draw, 1), new(12, "北平", "ol:map-beiping", Draw, 1),
             new(22, "范阳", "ol:map-fanyang", Draw, 1), new(25, "带方", "ol:map-daifang", Draw, 2)]),
        new("并州", "ol:map-bingzhou", 24, [4, 8, 9, 10, 12, 13, 14, 17, 18, 19, 20, 24],
            [new(4, "雁门", "ol:map-yanmen", Move, 2, Suit.Club), new(13, "九原", "ol:map-jiuyuan", Draw, 1),
             new(17, "祁县", "ol:map-qixian", Draw, 1), new(20, "武乡", "ol:map-wuxiang", Draw, 1)]),
        new("凉州", "ol:map-liangzhou-xi", 25, [1, 2, 3, 6, 7, 12, 13, 14, 17, 19, 20, 22, 25],
            [new(3, "居延", "ol:map-juyan", Move, 1, Suit.Heart), new(6, "敦煌", "ol:map-dunhuang", Draw, 3),
             new(12, "玉门", "ol:map-yumen", Move, 2, Suit.Diamond), new(14, "武威", "ol:map-wuwei", Draw, 2)]),
        new("宁州", "ol:map-ningzhou", 6, [6, 11, 12, 13, 16, 17, 18, 19, 20, 22, 23, 24],
            [new(13, "滇池", "ol:map-dianchi", Recover, 1), new(16, "哀牢", "ol:map-ailao", Draw, 3),
             new(19, "句町", "ol:map-juting", Move, 2, Suit.Heart), new(22, "南涪", "ol:map-nanfu", Recover, 1)])
    ]);
}
