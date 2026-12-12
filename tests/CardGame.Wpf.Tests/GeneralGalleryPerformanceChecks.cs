using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Wpf.Controls;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class GeneralGalleryPerformanceChecks
{
    public static void VisibleRowsAndPortraitCost(string output)
    {
        var content = StandardContentRegistry.CreateWithClassicGenerals();
        using var model = new MainViewModel(false, 17, true, new MemorySaveStore(),
            historyStore: new MemoryMatchHistoryStore(), preferencesStore: new MemoryPlayerPreferencesStore(),
            contentRegistry: content)
        { IsMotionEnabled = false, IsSoundEnabled = false, IsMusicEnabled = false };
        var panel = new GeneralGalleryPanel { DataContext = model };
        var revision = Program.Engine(model).Revision;
        try
        {
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var timer = Stopwatch.StartNew();
            model.OpenGeneralGalleryCommand.Execute(null);
            Program.Render(panel, 1440, 900, null);
            timer.Stop();
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var count = Portraits().Length;
            var coldMs = timer.Elapsed.TotalMilliseconds;
            Console.WriteLine($"Gallery first open: {coldMs:F1} ms, {count}/{model.GeneralGalleryEntries.Count} portrait controls, {bytes:N0} managed bytes.");
            Program.Assert(count is > 0 and <= 64 && count < model.GeneralGalleryEntries.Count / 2 && bytes < 20_000_000,
                "Opening the gallery must realize a bounded viewport, without allocating controls for the entire catalogue.");
            var firstPortrait = Portraits().First();
            var firstEntry = (GeneralGalleryEntryViewModel)firstPortrait.DataContext;
            var thumbnail = (ImageBrush)firstEntry.Portrait.ThumbnailBrush;
            Program.Assert(thumbnail.ImageSource is BitmapSource { PixelWidth: <= 256 } &&
                Program.Find<Grid>(firstPortrait).Any(grid => ReferenceEquals(grid.Background, thumbnail)),
                "The actual browse card must use a decoded thumbnail instead of the full artwork.");
            Program.Render(panel, 1440, 900, Path.Combine(output, "general-gallery-first-open.png"));

            model.CloseGeneralGalleryCommand.Execute(null);
            Program.Render(panel, 1440, 900, null);
            timer.Restart();
            model.OpenGeneralGalleryCommand.Execute(null);
            Program.Render(panel, 1440, 900, null);
            timer.Stop();
            Console.WriteLine($"Gallery reopen: {timer.Elapsed.TotalMilliseconds:F1} ms.");
            var reopenMs = timer.Elapsed.TotalMilliseconds;
            var cards = (GeneralGalleryItemsControl)panel.FindName("GeneralGalleryCards");
            var scroller = Program.Find<ScrollViewer>(cards).Single();
            scroller.ScrollToEnd();
            Program.Render(panel, 1440, 900, null);
            Program.Render(panel, 1440, 900, Path.Combine(output, "general-gallery-bottom.png"));
            Program.Assert(Portraits().Length <= 64 && Portraits().Any(button =>
                    ReferenceEquals(button.DataContext, model.GeneralGalleryEntries.Last())),
                "Scrolling must realize the final general and retire offscreen portrait controls.");

            model.SelectGeneralGallerySeriesCommand.Execute("other");
            Program.Render(panel, 1440, 900, null);
            Program.Assert(model.GeneralGalleryEntries.Count > 100 && Portraits().Length <= 64 &&
                scroller.VerticalOffset == 0 &&
                Portraits().All(button => ((GeneralGalleryEntryViewModel)button.DataContext).SeriesId == "other"),
                "A large single series must also virtualize its rows.");

            model.SelectGeneralGallerySeriesCommand.Execute("shi");
            foreach (var (name, id) in new[] { ("势孙峻", "sun-jun"), ("势邓艾", "deng-ai") })
            {
                model.GeneralGallerySearchText = name;
                var matchingIds = model.GeneralGalleryEntries.Select(entry => entry.GeneralId).ToHashSet(StringComparer.Ordinal);
                Program.Assert(matchingIds.Contains($"mobile:shi-{id}") && matchingIds.Contains($"card:overseas-shi-{id}"),
                    $"The 势 series search must show the mobile and overseas editions of {name} separately.");
            }

            model.GeneralGallerySearchText = "势陈到";
            var mobileChenDao = CheckEdition("mobile:shi-chen-dao", "势陈到", "shi", "shu", 4, "mobile-shi-chen-dao",
                "mobile:shi-wanglie", "mobile:shi-hongyi");
            var overseasChenDao = CheckEdition("card:overseas-shi-chen-dao", "势陈到·海外服", "shi", "shu", 4, "mobile-shi-chen-dao",
                "mobile:shi-wanglie", "card:overseas-shi-hongyi");
            var testChenDao = CheckEdition("card:test-shi-chen-dao", "势陈到·测试版", "shi", "shu", 4, "mobile-shi-chen-dao",
                "mobile:shi-wanglie", "card:test-shi-hongyi");
            Program.Assert(mobileChenDao.Skills[1].Description.Contains("造成或受到伤害后", StringComparison.Ordinal) &&
                overseasChenDao.Skills[1].Description.Contains("至多拥有5枚", StringComparison.Ordinal) &&
                testChenDao.Skills[1].Description.Contains("至多拥有4枚", StringComparison.Ordinal) &&
                testChenDao.Skills[1].Description.Contains("每造成或受到1点伤害", StringComparison.Ordinal),
                "The three Hongyi descriptions distinguish the mark caps and the per-point damage rule.");

            model.GeneralGallerySearchText = "势邓艾";
            var mobileDengAi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-deng-ai");
            var peakDengAi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:peak-doudizhu-shi-deng-ai");
            var peakZaoxian = peakDengAi.Skills.Single(skill => skill.Name == "凿险").Description;
            Program.Assert(peakDengAi.Name == "势邓艾·巅峰斗地主" && peakDengAi.SeriesId == "shi" &&
                peakDengAi.IsPlayable && peakDengAi.HealthImages.Count == 4 && peakDengAi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(peakDengAi.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileDengAi.GeneralId)?.LocalPath &&
                peakDengAi.Skills.Single(skill => skill.Name == "屯田").Description.Contains("各摸一张牌", StringComparison.Ordinal) &&
                mobileDengAi.Skills.Single(skill => skill.Name == "屯田").Description.Contains("红桃牌", StringComparison.Ordinal) &&
                peakZaoxian.Contains("获得1枚“凿”", StringComparison.Ordinal) &&
                peakZaoxian.Contains("3、5、7点档位，从弃牌堆", StringComparison.Ordinal) &&
                peakZaoxian.Contains("一并获得", StringComparison.Ordinal) &&
                content.Generals[peakDengAi.GeneralId].SkillIds.SequenceEqual(["card:peak-doudizhu-shi-tuntian", "card:peak-doudizhu-shi-zaoxian", "mobile:shi-jixi"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(peakDengAi.GeneralId),
                "The 势 gallery shows Peak Dou Dizhu Deng Ai with his draw and automatic discard rewards, shared Jixi, and existing portrait.");

            model.GeneralGallerySearchText = "势国渊";
            var mobileGuoYuan = CheckEdition("mobile:shi-guo-yuan", "势国渊", "shi", "wei", 3, "mobile-shi-guo-yuan",
                "mobile:shi-qingdao", "mobile:shi-xiugeng", "mobile:shi-chenshe");
            var eliteIGuoYuan = CheckEdition("card:elite-i-shi-guo-yuan", "势国渊·精英测试I", "shi", "wei", 3, "mobile-shi-guo-yuan",
                "mobile:shi-qingdao", "card:elite-i-shi-xiugeng", "card:elite-i-shi-chenshe");
            var eliteIIGuoYuan = CheckEdition("card:elite-ii-shi-guo-yuan", "势国渊·精英测试II", "shi", "wei", 3, "mobile-shi-guo-yuan",
                "mobile:shi-qingdao", "card:elite-ii-shi-xiugeng", "card:elite-ii-shi-chenshe");
            var eliteIIIGuoYuan = CheckEdition("card:elite-iii-shi-guo-yuan", "势国渊·精英测试III", "shi", "wei", 3, "mobile-shi-guo-yuan",
                "mobile:shi-qingdao", "card:elite-iii-shi-xiugeng", "card:elite-ii-shi-chenshe");
            var peakGuoYuan = CheckEdition("card:peak-doudizhu-shi-guo-yuan", "势国渊·巅峰斗地主", "shi", "wei", 3, "mobile-shi-guo-yuan",
                "card:peak-doudizhu-shi-qingdao", "mobile:shi-xiugeng", "mobile:shi-chenshe");
            Program.Assert(peakGuoYuan.Skills.Single(skill => skill.Name == "清蹈").Description.Contains("没有则摸一张牌", StringComparison.Ordinal) &&
                mobileGuoYuan.Skills[0].Description.Contains("牌堆或弃牌堆", StringComparison.Ordinal),
                "The 势 gallery distinguishes the Peak Dou Dizhu Qingdao fallback from the mobile card search.");
            Program.Assert(eliteIGuoYuan.Skills[1].Description.Contains("至多两名", StringComparison.Ordinal) &&
                eliteIIGuoYuan.Skills[1].Description.Contains("至多三名", StringComparison.Ordinal) &&
                eliteIIGuoYuan.Skills[1].Description.Contains("摸至记录值", StringComparison.Ordinal) &&
                eliteIIIGuoYuan.Skills[1].Description.Contains("摸两张牌", StringComparison.Ordinal) &&
                eliteIIIGuoYuan.Skills[1].Description.Contains("两项均执行", StringComparison.Ordinal),
                "Elite Xiugeng descriptions show the participant limits and the effects at equal hand size.");
            Program.Assert(!content.Skills["mobile:shi-chenshe"].Tags.HasFlag(SkillTag.Limited) &&
                content.Skills["card:elite-i-shi-chenshe"].Tags.HasFlag(SkillTag.Limited) &&
                content.Skills["card:elite-ii-shi-chenshe"].Tags.HasFlag(SkillTag.Limited) &&
                eliteIGuoYuan.Skills[2].Description.Contains("花色", StringComparison.Ordinal) &&
                eliteIIGuoYuan.Skills[2].Description.Contains("颜色", StringComparison.Ordinal),
                "The two limited Chenshe rules compare suits in Elite I and colors in Elite II and III.");

            model.GeneralGallerySearchText = "势董昭";
            var peakDongZhao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:peak-doudizhu-shi-dong-zhao");
            Program.Assert(peakDongZhao.Name == "势董昭·巅峰斗地主" && peakDongZhao.SeriesId == "shi" && peakDongZhao.IsPlayable &&
                peakDongZhao.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(peakDongZhao.GeneralId)?.LocalPath == GeneralArt.GetSkin("mobile:shi-dong-zhao")?.LocalPath &&
                content.Generals[peakDongZhao.GeneralId].SkillIds.SequenceEqual(["card:peak-doudizhu-shi-miaolue", "mobile:shi-yingjia"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(peakDongZhao.GeneralId),
                "The 势 gallery shows Peak Dou Dizhu Dong Zhao with the shared Yingjia and his existing portrait.");

            model.GeneralGallerySearchText = "势娄圭";
            CheckEdition("mobile:shi-lou-gui", "势娄圭", "shi", "wei", 3, "mobile-shi-lou-gui",
                "mobile:shi-guansha", "mobile:shi-jiyu");
            CheckEdition("card:test-shi-lou-gui", "势娄圭·测试版", "shi", "wei", 3, "mobile-shi-lou-gui",
                "mobile:shi-guansha", "card:test-shi-jiyu");
            CheckEdition("card:elite-i-shi-lou-gui", "势娄圭·精英测试I", "shi", "wei", 3, "mobile-shi-lou-gui",
                "mobile:shi-guansha", "card:elite-i-shi-jiyu");

            model.GeneralGallerySearchText = "势王昶";
            var mobileWangChang = CheckEdition("mobile:shi-wang-chang", "势王昶", "shi", "wei", 3, "mobile-shi-wang-chang",
                "mobile:shi-kaiji", "mobile:shi-shepan");
            var eliteIWangChang = CheckEdition("card:elite-i-shi-wang-chang", "势王昶·精英测试I", "shi", "wei", 3, "mobile-shi-wang-chang",
                "mobile:shi-kaiji", "card:elite-i-shi-shepan");
            var eliteIIIWangChang = CheckEdition("card:elite-iii-shi-wang-chang", "势王昶·精英测试III", "shi", "wei", 3, "mobile-shi-wang-chang",
                "card:elite-iii-shi-kaiji", "mobile:shi-shepan");
            Program.Assert(eliteIWangChang.Skills[0].Description.Contains("非基本牌", StringComparison.Ordinal) &&
                eliteIWangChang.Skills[1].Description.Contains("基本牌或普通锦囊牌", StringComparison.Ordinal) &&
                eliteIWangChang.Skills[1].Description.Contains("区域内", StringComparison.Ordinal) &&
                mobileWangChang.Skills[1].Description.Contains("一张手牌", StringComparison.Ordinal) &&
                eliteIIIWangChang.Skills.Single(skill => skill.Name == "开济").Description.Contains("方块牌", StringComparison.Ordinal),
                "Wang Chang's editions show the distinct Kaiji draw conditions and Shepan card choices.");

            model.GeneralGallerySearchText = "势孙韶";
            var mobileSunShao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-sun-shao");
            var eliteSunShao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:elite-i-shi-sun-shao");
            Program.Assert(eliteSunShao.Name == "势孙韶·精英测试I" && eliteSunShao.IsPlayable &&
                eliteSunShao.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(eliteSunShao.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileSunShao.GeneralId)?.LocalPath &&
                !eliteSunShao.Skills.Single(skill => skill.Name == "筑墼").Description.Contains("护甲", StringComparison.Ordinal) &&
                mobileSunShao.Skills.Single(skill => skill.Name == "筑墼").Description.Contains("护甲", StringComparison.Ordinal) &&
                content.Generals[eliteSunShao.GeneralId].SkillIds.SequenceEqual(["mobile:shi-ganjue", "card:elite-i-shi-zhuji"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(eliteSunShao.GeneralId),
                "The 势 gallery shows both Sun Shao editions with their respective Zhuji reward choices and existing portrait.");

            model.GeneralGallerySearchText = "势杨弘";
            var mobileYangHong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-yang-hong");
            var eliteYangHong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:elite-i-shi-yang-hong");
            Program.Assert(eliteYangHong.Name == "势杨弘·精英测试I" && eliteYangHong.IsPlayable &&
                eliteYangHong.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(eliteYangHong.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileYangHong.GeneralId)?.LocalPath &&
                mobileYangHong.Skills.Single(skill => skill.Name == "远谟").Description.Contains("至多为5", StringComparison.Ordinal) &&
                content.Generals[eliteYangHong.GeneralId].SkillIds.SequenceEqual(["mobile:shi-jijian", "card:elite-i-shi-yuanmo"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(eliteYangHong.GeneralId),
                "The 势 gallery shows Elite I Yang Hong with his declared Yuanmo and shared Jijian and portrait.");

            model.GeneralGallerySearchText = "势桓阶";
            var mobileHuanJie = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-huan-jie");
            var overseasHuanJie = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:overseas-shi-huan-jie");
            Program.Assert(overseasHuanJie.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(overseasHuanJie.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileHuanJie.GeneralId)?.LocalPath,
                "The 势 series lists both Huan Jie editions and loads the reused portrait for the overseas entry.");

            model.GeneralGallerySearchText = "势太史慈";
            var mobileTaiShiCi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-tai-shi-ci");
            var overseasTaiShiCi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:overseas-shi-tai-shi-ci");
            Program.Assert(overseasTaiShiCi.Name == "势太史慈·海外服" && overseasTaiShiCi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(overseasTaiShiCi.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileTaiShiCi.GeneralId)?.LocalPath &&
                mobileTaiShiCi.Skills.Single(skill => skill.Name == "战烈").Description.Contains("摸两张牌", StringComparison.Ordinal) &&
                overseasTaiShiCi.Skills.Single(skill => skill.Name == "战烈").Description.Contains("摸三张牌", StringComparison.Ordinal),
                "The 势 series lists both Tai Shi Ci editions with the shared portrait and each edition's Zhanlie reward.");

            model.GeneralGallerySearchText = "势曹真";
            var mobileCaoZhen = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-cao-zhen");
            var overseasCaoZhen = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:overseas-shi-cao-zhen");
            Program.Assert(overseasCaoZhen.Name == "势曹真·海外服" && overseasCaoZhen.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(overseasCaoZhen.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileCaoZhen.GeneralId)?.LocalPath &&
                mobileCaoZhen.Skills.Single(skill => skill.Name == "伺锋").Description.Contains("颜色不同", StringComparison.Ordinal) &&
                overseasCaoZhen.Skills.Single(skill => skill.Name == "伺锋").Description.Contains("花色不同", StringComparison.Ordinal),
                "The 势 gallery loads both Cao Zhen editions and displays each edition's comparison rule.");

            model.GeneralGallerySearchText = "势孙綝";
            var mobileSunChen = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-sun-chen");
            var overseasSunChen = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:overseas-shi-sun-chen");
            Program.Assert(overseasSunChen.Name == "势孙綝·海外服" && overseasSunChen.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(overseasSunChen.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileSunChen.GeneralId)?.LocalPath,
                "The 势 series lists both Sun Chen editions with the shared local portrait.");
            var mobileNigu = mobileSunChen.Skills.Single(skill => skill.Name == "逆固").Description;
            var overseasNigu = overseasSunChen.Skills.Single(skill => skill.Name == "逆固").Description;
            var mobileLulian = mobileSunChen.Skills.Single(skill => skill.Name == "戮连").Description;
            var overseasLulian = overseasSunChen.Skills.Single(skill => skill.Name == "戮连").Description;
            Program.Assert(mobileNigu.Contains("伤害", StringComparison.Ordinal) &&
                overseasNigu.Contains("交", StringComparison.Ordinal) && !overseasNigu.Contains("伤害", StringComparison.Ordinal) &&
                (mobileLulian.Contains("最低", StringComparison.Ordinal) || mobileLulian.Contains("最小", StringComparison.Ordinal)) &&
                overseasLulian.Contains("存活角色", StringComparison.Ordinal) && overseasLulian.Contains("自己", StringComparison.Ordinal),
                "The two Sun Chen entries show their own Nigu rewards and Lulian fire targets.");

            foreach (var (search, edition, id, firstSkill, secondSkill) in new[]
            {
                ("势辛宪英", "精英测试I", "card:elite-i-shi-xin-xian-ying", "card:elite-i-shi-jiejie", "mobile:shi-qingshi"),
                ("势陆郁生", "精英测试I", "card:elite-i-shi-lu-yu-sheng", "card:elite-i-shi-runwei", "mobile:shi-shuanghuai"),
                ("势孙峻", "测试服", "card:test-shi-sun-jun", "card:test-shi-xiongtu", "mobile:shi-xianshuai")
            })
            {
                model.GeneralGallerySearchText = search;
                var entry = model.GeneralGalleryEntries.Single(item => item.GeneralId == id);
                var mobile = model.GeneralGalleryEntries.Single(item => item.Name == search);
                Program.Assert(entry.Name == $"{search}·{edition}" && entry.IsPlayable && entry.SeriesId == "shi" &&
                    entry.HealthImages.Count == 3 && entry.Portrait.Image is BitmapSource &&
                    GeneralArt.GetSkin(id)?.LocalPath == GeneralArt.GetSkin(mobile.GeneralId)?.LocalPath &&
                    content.Generals[id].SkillIds.SequenceEqual([firstSkill, secondSkill]) &&
                    entry.Skills[0].Description != mobile.Skills[0].Description &&
                    entry.Skills[1].Description == mobile.Skills[1].Description &&
                    content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(id),
                    $"{id} has its own first skill and shares the mobile second skill and portrait.");
            }

            model.GeneralGallerySearchText = "势陆郁生";
            var mobileLuYuSheng = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-lu-yu-sheng");
            var overseasLuYuSheng = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:overseas-shi-lu-yu-sheng");
            Program.Assert(overseasLuYuSheng.Name == "势陆郁生·海外服" && overseasLuYuSheng.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(overseasLuYuSheng.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileLuYuSheng.GeneralId)?.LocalPath &&
                mobileLuYuSheng.Skills.Single(skill => skill.Name == "霜怀").Description.Contains("其他角色", StringComparison.Ordinal) &&
                overseasLuYuSheng.Skills.Single(skill => skill.Name == "霜怀").Description.Contains("包括自己", StringComparison.Ordinal),
                "The 势 gallery shows both Lu Yu Sheng editions with their shared portrait and edition-specific Shuanghuai targets.");

            model.GeneralGallerySearchText = "势于吉";
            var mobileYuJi = CheckEdition("mobile:shi-yu-ji", "势于吉", "shi", "qun", 3, "mobile-shi-yu-ji",
                "mobile:shi-fuji", "mobile:shi-daozhuan");
            var overseasYuJi = CheckEdition("card:overseas-shi-yu-ji", "势于吉·海外服", "shi", "qun", 3, "mobile-shi-yu-ji",
                "card:overseas-shi-fuji", "mobile:shi-daozhuan");
            var eliteYuJi = CheckEdition("card:elite-iv-shi-yu-ji", "势于吉·精英测试IV", "shi", "qun", 3, "mobile-shi-yu-ji",
                "card:elite-iv-shi-fuji", "mobile:shi-daozhuan");
            Program.Assert(mobileYuJi.Skills[0].Description.Contains("最少，你摸一张牌", StringComparison.Ordinal) &&
                overseasYuJi.Skills[0].Description.Contains("最少，你摸两张牌", StringComparison.Ordinal) &&
                eliteYuJi.Skills[0].Description.Contains("最少，你摸一张牌", StringComparison.Ordinal) &&
                eliteYuJi.Skills[0].Description.Contains("结算结束后摸两张牌", StringComparison.Ordinal),
                "The three Fuji descriptions distinguish the minimum-hand draw from the Dodge reward.");

            model.GeneralGallerySearchText = "势钟会";
            var mobileZhongHui = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-zhong-hui");
            var springAutumnZhongHui = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:spring-autumn-shi-zhong-hui");
            Program.Assert(mobileZhongHui.Name == "势钟会" && springAutumnZhongHui.Name == "势钟会·春秋演墨" &&
                springAutumnZhongHui.SeriesId == "shi" && springAutumnZhongHui.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(springAutumnZhongHui.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileZhongHui.GeneralId)?.LocalPath &&
                springAutumnZhongHui.Skills.Single(skill => skill.Name == "挟志").Description.Contains("增加本次体力变化值", StringComparison.Ordinal) &&
                springAutumnZhongHui.Skills.Single(skill => skill.Name == "克昌").Description.Contains("群势力", StringComparison.Ordinal),
                "The 势 gallery lists the offline Zhong Hui independently, with the existing portrait and the offline Xiezhi text.");

            model.GeneralGallerySearchText = "势张燕";
            var mobileZhangYan = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-zhang-yan");
            var springAutumnZhangYan = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:spring-autumn-shi-zhang-yan");
            Program.Assert(springAutumnZhangYan.Name == "势张燕·春秋演墨" && springAutumnZhangYan.SeriesId == "shi" &&
                springAutumnZhangYan.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(springAutumnZhangYan.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileZhangYan.GeneralId)?.LocalPath &&
                springAutumnZhangYan.Skills.Single(skill => skill.Name == "飞径").Description.Contains("依次各选择并弃置", StringComparison.Ordinal) &&
                mobileZhangYan.Skills.Single(skill => skill.Name == "飞径").Description.Contains("同时展示", StringComparison.Ordinal) &&
                springAutumnZhangYan.Skills.Single(skill => skill.Name == "骁戈").Description == mobileZhangYan.Skills.Single(skill => skill.Name == "骁戈").Description,
                "The 势 gallery shows the different Feijing orders and shared Xiaoge with the local Zhang Yan portrait.");
            foreach (var (version, limit) in new[] { ("i", (int?)null), ("ii", 1) })
            {
                var edition = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == $"card:elite-{version}-shi-zhang-yan");
                var feijingId = $"card:elite-{version}-shi-feijing";
                Program.Assert(edition.IsPlayable && edition.SeriesId == "shi" && edition.HealthImages.Count == 4 &&
                    edition.Portrait.Image is BitmapSource &&
                    GeneralArt.GetSkin(edition.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileZhangYan.GeneralId)?.LocalPath &&
                    content.Generals[edition.GeneralId].SkillIds.SequenceEqual([feijingId, "mobile:shi-xiaoge"]) &&
                    content.Skills[feijingId].Program!.Triggers.Single().UsageLimit == limit &&
                    content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(edition.GeneralId),
                    "The two Elite Zhang Yan editions have distinct path limits and share Xiaoge.");
            }

            model.GeneralGallerySearchText = "势黄祖";
            var mobileHuangZu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-huang-zu");
            var springAutumnHuangZu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:spring-autumn-shi-huang-zu");
            Program.Assert(springAutumnHuangZu.Name == "势黄祖·春秋演墨" && springAutumnHuangZu.SeriesId == "shi" &&
                springAutumnHuangZu.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(springAutumnHuangZu.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileHuangZu.GeneralId)?.LocalPath &&
                springAutumnHuangZu.Skills.Single(skill => skill.Name == "断鞅").Description.Contains("选择一张", StringComparison.Ordinal) &&
                mobileHuangZu.Skills.Single(skill => skill.Name == "断鞅").Description.Contains("随机", StringComparison.Ordinal) &&
                content.Generals[springAutumnHuangZu.GeneralId].SkillIds[0] == content.Generals[mobileHuangZu.GeneralId].SkillIds[0],
                "The 势 gallery shows selectable Duanyang, the shared Chizhang registration and the local Huang Zu portrait.");

            model.GeneralGallerySearchText = "势庞羲";
            var mobilePangXi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-pang-xi");
            var springAutumnPangXi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:spring-autumn-shi-pang-xi");
            Program.Assert(springAutumnPangXi.Name == "势庞羲·春秋演墨" && springAutumnPangXi.SeriesId == "shi" &&
                springAutumnPangXi.IsPlayable && springAutumnPangXi.HealthImages.Count == 3 &&
                springAutumnPangXi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(springAutumnPangXi.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobilePangXi.GeneralId)?.LocalPath &&
                springAutumnPangXi.Skills.Single(skill => skill.Name == "匡襄").Description.Contains("失去最后的手牌", StringComparison.Ordinal) &&
                content.Generals[springAutumnPangXi.GeneralId].SkillIds[0] == content.Generals[mobilePangXi.GeneralId].SkillIds[0],
                "The 势 gallery shows the spring-autumn Kuangxiang text with shared Xuye and Pang Xi's local portrait.");

            model.GeneralGallerySearchText = "势鲁肃";
            var mobileLuSu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-lu-su");
            CheckEdition("card:test-shi-lu-su", "势鲁肃·测试版", "shi", "wu", 3, "mobile-shi-lu-su",
                "card:test-shi-haoshi", "card:test-shi-dimeng");
            CheckEdition("card:elite-i-shi-lu-su", "势鲁肃·精英测试I", "shi", "wu", 3, "mobile-shi-lu-su",
                "card:elite-i-shi-haoshi", "card:elite-i-shi-dimeng");
            var eliteLuSu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:elite-iii-shi-lu-su");
            Program.Assert(eliteLuSu.Name == "势鲁肃·精英测试III" && eliteLuSu.SeriesId == "shi" &&
                eliteLuSu.IsPlayable && eliteLuSu.HealthImages.Count == 3 &&
                eliteLuSu.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(eliteLuSu.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileLuSu.GeneralId)?.LocalPath &&
                eliteLuSu.Skills.Single(skill => skill.Name == "好施").Description.Contains("补至四张", StringComparison.Ordinal) &&
                mobileLuSu.Skills.Single(skill => skill.Name == "好施").Description.Contains("摸至三张", StringComparison.Ordinal) &&
                content.Generals[eliteLuSu.GeneralId].SkillIds.Contains("mobile:shi-dimeng") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(eliteLuSu.GeneralId),
                "The 势 gallery lists the Elite III Haoshi refill with shared Dimeng and Lu Su's local portrait.");
            var eliteIILuSu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:elite-ii-shi-lu-su");
            Program.Assert(eliteIILuSu.IsPlayable && eliteIILuSu.SeriesId == "shi" && eliteIILuSu.HealthImages.Count == 3 &&
                eliteIILuSu.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(eliteIILuSu.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileLuSu.GeneralId)?.LocalPath &&
                content.Generals[eliteIILuSu.GeneralId].SkillIds.SequenceEqual(["card:elite-ii-shi-haoshi", "mobile:shi-dimeng"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(eliteIILuSu.GeneralId),
                "The Elite II Lu Su entry exposes the HP-limited Haoshi and the shared Dimeng.");

            model.SelectGeneralGallerySeriesCommand.Execute("boundary-fame");
            model.GeneralGallerySearchText = "界辛宪英";
            var olXinXianying = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:ol-jie-xin-xianying");
            var xinVariants = content.Modes["identity:classic-8"].GeneralVariantGroups!["character:xin-xian-ying"];
            Program.Assert(olXinXianying.IsPlayable && olXinXianying.SeriesId == "boundary-fame" &&
                olXinXianying.HealthImages.Count == 3 && olXinXianying.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(olXinXianying.GeneralId)?.LocalPath == GeneralArt.GetSkin("classic:xin-xianying")?.LocalPath &&
                olXinXianying.Skills.Select(skill => skill.Name).SequenceEqual(["才识", "忠鉴"]) &&
                new[] { olXinXianying.GeneralId, "classic:xin-xianying", "mobile:shi-xin-xian-ying",
                    "card:elite-i-shi-xin-xian-ying" }.All(xinVariants.Contains),
                "Jie Xin Xianying is in Jie Yijiang and classic identity groups all four editions as one character.");

            model.GeneralGallerySearchText = "界曹节";
            var olCaoJie = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:ol-jie-cao-jie");
            Program.Assert(olCaoJie.IsPlayable && olCaoJie.SeriesId == "boundary-fame" && olCaoJie.HealthImages.Count == 3 &&
                olCaoJie.Portrait.Image is BitmapSource &&
                olCaoJie.Skills.Select(skill => skill.Name).SequenceEqual(["守玺", "惠民"]) &&
                content.Generals[olCaoJie.GeneralId].SkillIds.SequenceEqual(["card:ol-jie-shouxi", "card:ol-jie-huimin"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(olCaoJie.GeneralId),
                "The OL Jie Cao Jie entry has its own two skills in the Jie Yijiang gallery and identity pool.");

            model.GeneralGallerySearchText = "界曹冲";
            var caoChongIds = model.GeneralGalleryEntries.Select(entry => entry.GeneralId).ToHashSet(StringComparer.Ordinal);
            Program.Assert(caoChongIds.Contains("boundary:cao-chong") && caoChongIds.Contains("card:anniversary-jie-cao-chong"),
                "The 界一将 series search must show both Cao Chong editions as separate entries.");

            model.GeneralGallerySearchText = "界曹彰";
            var boundaryCaoZhang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:cao-zhang");
            var mobileCaoZhang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:cao-zhang-mobile");
            var anniversaryCaoZhang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-cao-zhang");
            Program.Assert(boundaryCaoZhang.Name == "界曹彰" && mobileCaoZhang.Name == "界曹彰·移动版" &&
                anniversaryCaoZhang.Name == "界曹彰·一将成名" && anniversaryCaoZhang.SeriesId == "boundary-fame" &&
                anniversaryCaoZhang.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryCaoZhang.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileCaoZhang.GeneralId)?.LocalPath,
                "The 界一将 gallery lists the three Cao Zhang editions separately and displays the reused mobile portrait.");
            var anniversaryJiangchi = anniversaryCaoZhang.Skills.Single(skill => skill.Name == "将驰").Description;
            Program.Assert(anniversaryJiangchi.Contains("打出", StringComparison.Ordinal) &&
                anniversaryJiangchi != boundaryCaoZhang.Skills.Single(skill => skill.Name == "将驰").Description &&
                anniversaryJiangchi != mobileCaoZhang.Skills.Single(skill => skill.Name == "将驰").Description,
                "The anniversary entry displays its own Jiangchi text, including the restriction on responding with Slash.");

            model.GeneralGallerySearchText = "界马岱";
            var maDaiIds = model.GeneralGalleryEntries.Select(entry => entry.GeneralId).ToHashSet(StringComparer.Ordinal);
            Program.Assert(maDaiIds.Contains("boundary:ma-dai-mobile") && maDaiIds.Contains("card:overseas-jie-ma-dai"),
                "The 界一将 series search must show both mobile Ma Dai editions as separate entries.");

            model.GeneralGallerySearchText = "界郭淮";
            var anniversaryGuoHuai = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-guo-huai");
            Program.Assert(model.GeneralGalleryEntries.Any(entry => entry.GeneralId == "boundary:guo-huai-mobile") &&
                anniversaryGuoHuai.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryGuoHuai.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary:guo-huai")?.LocalPath,
                "The 界一将 search shows both Guo Huai editions, including the anniversary entry with its reused boundary portrait.");

            model.GeneralGallerySearchText = "界文聘";
            var anniversaryWenPin = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-wen-pin");
            Program.Assert(anniversaryWenPin.Name == "界文聘·一将成名" && anniversaryWenPin.SeriesId == "boundary-fame" &&
                anniversaryWenPin.Skills.Single().Name == "镇卫",
                "The 界一将 search displays Wen Pin's separate anniversary entry and its Zhenwei skill.");

            model.GeneralGallerySearchText = "界全琮";
            var mobileQuanCong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:quan-cong-mobile");
            var anniversaryQuanCong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-quan-cong");
            Program.Assert(mobileQuanCong.Name == "界全琮·移动版" && anniversaryQuanCong.Name == "界全琮·一将成名" &&
                anniversaryQuanCong.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryQuanCong.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileQuanCong.GeneralId)?.LocalPath,
                "The 界一将 gallery shows both Quan Cong editions with separate names and their shared local portrait.");
            var anniversaryYaoming = anniversaryQuanCong.Skills.Single(skill => skill.Name == "邀名").Description;
            Program.Assert(anniversaryYaoming.Contains("各限一次", StringComparison.Ordinal) &&
                anniversaryYaoming.Contains("一张手牌", StringComparison.Ordinal) &&
                anniversaryYaoming.Contains("摸一张牌", StringComparison.Ordinal) &&
                anniversaryYaoming.Contains("至多两张", StringComparison.Ordinal) &&
                anniversaryYaoming.Contains("等量", StringComparison.Ordinal),
                "The anniversary entry shows its three Yaoming options and their independent limits.");

            model.GeneralGallerySearchText = "界顾雍";
            var mobileGuYong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:gu-yong-mobile");
            var anniversaryGuYong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-gu-yong");
            Program.Assert(mobileGuYong.Name == "界顾雍·移动版" && anniversaryGuYong.Name == "界顾雍·一将成名" &&
                anniversaryGuYong.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryGuYong.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileGuYong.GeneralId)?.LocalPath,
                "The 界一将 gallery shows the two Gu Yong editions as separate entries with their shared portrait.");
            foreach (var skillName in new[] { "慎行", "秉壹" })
                Program.Assert(anniversaryGuYong.Skills.Single(skill => skill.Name == skillName).Description !=
                    mobileGuYong.Skills.Single(skill => skill.Name == skillName).Description,
                    $"The anniversary entry shows its own {skillName} rule text.");

            model.GeneralGallerySearchText = "界吴国太";
            var anniversaryWuGuoTai = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-wu-guo-tai");
            Program.Assert(anniversaryWuGuoTai.Name == "界吴国太·一将成名" &&
                anniversaryWuGuoTai.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryWuGuoTai.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary:wu-guo-tai")?.LocalPath &&
                anniversaryWuGuoTai.Skills.Single(skill => skill.Name == "甘露").Description.Contains("交换后", StringComparison.Ordinal) &&
                anniversaryWuGuoTai.Skills.Single(skill => skill.Name == "补益").Description.Contains("最后一张手牌", StringComparison.Ordinal),
                "The 界一将 gallery gives anniversary Wu Guo Tai her own two skill texts and the existing boundary portrait.");

            model.GeneralGallerySearchText = "界周仓";
            var anniversaryZhouCang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-zhou-cang");
            var mobileZhouCang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:zhou-cang-mobile");
            Program.Assert(anniversaryZhouCang.Name == "界周仓·一将成名" &&
                anniversaryZhouCang.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryZhouCang.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileZhouCang.GeneralId)?.LocalPath &&
                anniversaryZhouCang.Skills.Single().Description.Contains("实际收到黑色牌", StringComparison.Ordinal),
                "The 界一将 gallery gives anniversary Zhou Cang his own Zhongyong rules and the existing local portrait.");

            model.GeneralGallerySearchText = "界朱治";
            var anniversaryZhuZhi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-zhu-zhi");
            var mobileZhuZhi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:zhu-zhi-mobile");
            Program.Assert(anniversaryZhuZhi.Name == "界朱治·一将成名" &&
                anniversaryZhuZhi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryZhuZhi.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileZhuZhi.GeneralId)?.LocalPath &&
                anniversaryZhuZhi.Skills.Single().Description.Contains("重铸", StringComparison.Ordinal) &&
                !mobileZhuZhi.Skills.Single().Description.Contains("重铸", StringComparison.Ordinal),
                "The 界一将 gallery distinguishes anniversary Zhu Zhi's recast from the mobile marker skill.");

            model.GeneralGallerySearchText = "界王异";
            var anniversaryWangYi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-wang-yi");
            var boundaryWangYi = content.Generals["boundary:wang-yi"];
            var mobileWangYi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:wang-yi-mobile");
            var zhenlieDescription = anniversaryWangYi.Skills.Single(skill => skill.Name == "贞烈").Description;
            var mijiDescription = anniversaryWangYi.Skills.Single(skill => skill.Name == "秘计").Description;
            Program.Assert(anniversaryWangYi.Name == "界王异·一将成名" && anniversaryWangYi.IsPlayable &&
                anniversaryWangYi.HealthImages.Count == 4 && mobileWangYi.HealthImages.Count == 3 &&
                anniversaryWangYi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryWangYi.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary:wang-yi")?.LocalPath &&
                content.Generals[anniversaryWangYi.GeneralId].SkillIds.SequenceEqual(boundaryWangYi.SkillIds) &&
                zhenlieDescription == content.GetSkill(boundaryWangYi.SkillIds[0]).Description &&
                mijiDescription == content.GetSkill(boundaryWangYi.AdditionalSkillIds!.Single()).Description &&
                zhenlieDescription.Contains("①获得使用者一张牌；②本回合结束阶段发动一次【秘计】。", StringComparison.Ordinal) &&
                mijiDescription.Contains("摸X张牌（X为你已损失的体力值），然后你可以交给其他角色至多X张牌", StringComparison.Ordinal) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryWangYi.GeneralId),
                "The 界一将 gallery and eight-player draft include four-HP Wang Yi with the shared boundary skill IDs and local portrait.");

            model.GeneralGallerySearchText = "界廖化";
            var anniversaryLiaoHua = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-liao-hua");
            Program.Assert(anniversaryLiaoHua.Name == "界廖化·一将成名" && anniversaryLiaoHua.IsPlayable &&
                anniversaryLiaoHua.SeriesId == "boundary-fame" && anniversaryLiaoHua.HealthImages.Count == 4 &&
                anniversaryLiaoHua.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryLiaoHua.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary:liao-hua")?.LocalPath &&
                anniversaryLiaoHua.Skills.Single(skill => skill.Name == "当先").Description.Contains("该阶段开始时", StringComparison.Ordinal) &&
                anniversaryLiaoHua.Skills.Single(skill => skill.Name == "伏枥").Description.Contains("可以选择是否执行", StringComparison.Ordinal) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryLiaoHua.GeneralId),
                "The 界一将 gallery shows anniversary Liao Hua with his own playable rules and the existing portrait.");

            model.GeneralGallerySearchText = "界韩当";
            var anniversaryHanDang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-han-dang");
            Program.Assert(anniversaryHanDang.Name == "界韩当·一将成名" && anniversaryHanDang.IsPlayable &&
                anniversaryHanDang.SeriesId == "boundary-fame" && anniversaryHanDang.HealthImages.Count == 4 &&
                anniversaryHanDang.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryHanDang.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary:han-dang")?.LocalPath &&
                anniversaryHanDang.Skills.Single(skill => skill.Name == "弓骑").Description.Contains("本阶段内", StringComparison.Ordinal) &&
                content.Generals[anniversaryHanDang.GeneralId].SkillIds.Contains("boundary:jiefan-current") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryHanDang.GeneralId),
                "The 界一将 gallery lists the phase-scoped Gongqi with the shared Jiefan and existing Han Dang portrait.");

            model.GeneralGallerySearchText = "界张嶷";
            var anniversaryZhangNi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-zhang-ni");
            var mobileZhangNi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:zhang-ni-mobile");
            Program.Assert(anniversaryZhangNi.Name == "界张嶷·一将成名" && anniversaryZhangNi.IsPlayable &&
                anniversaryZhangNi.SeriesId == "boundary-fame" && anniversaryZhangNi.HealthImages.Count == 5 &&
                mobileZhangNi.HealthImages.Count == 4 && anniversaryZhangNi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryZhangNi.GeneralId)?.LocalPath == GeneralArt.GetSkin(mobileZhangNi.GeneralId)?.LocalPath &&
                anniversaryZhangNi.Skills.Single(skill => skill.Name == "怃戎").Description.Contains("同时展示一张手牌", StringComparison.Ordinal) &&
                anniversaryZhangNi.Skills.Single(skill => skill.Name == "矢志").Description.Contains("造成伤害后，回复1点体力", StringComparison.Ordinal) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryZhangNi.GeneralId),
                "The 界一将 gallery shows five-HP Zhang Ni with the paired reveal, healing Shizhi, and existing local portrait.");

            model.GeneralGallerySearchText = "界关兴张苞";
            var anniversaryGuanXingZhangBao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-guan-xing-zhang-bao");
            Program.Assert(anniversaryGuanXingZhangBao.Name == "界关兴张苞·一将成名" && anniversaryGuanXingZhangBao.IsPlayable &&
                anniversaryGuanXingZhangBao.SeriesId == "boundary-fame" && anniversaryGuanXingZhangBao.HealthImages.Count == 4 &&
                anniversaryGuanXingZhangBao.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryGuanXingZhangBao.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary-guan-xing-zhang-bao")?.LocalPath &&
                anniversaryGuanXingZhangBao.Skills.Single(skill => skill.Name == "父魂").Description.Contains("本回合获得界【武圣】和界【咆哮】", StringComparison.Ordinal) &&
                anniversaryGuanXingZhangBao.Skills.Single(skill => skill.Name == "同心").Description.Contains("攻击范围+2", StringComparison.Ordinal) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryGuanXingZhangBao.GeneralId),
                "The 界一将 gallery shows Guan Xing and Zhang Bao with boundary parent skills, Tongxin, and the existing local portrait.");

            model.GeneralGallerySearchText = "界张松";
            var anniversaryZhangSong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-zhang-song");
            Program.Assert(anniversaryZhangSong.Name == "界张松·一将成名" && anniversaryZhangSong.IsPlayable &&
                anniversaryZhangSong.SeriesId == "boundary-fame" && anniversaryZhangSong.HealthImages.Count == 3 &&
                anniversaryZhangSong.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryZhangSong.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary-zhang-song")?.LocalPath &&
                content.Generals[anniversaryZhangSong.GeneralId].SkillIds.SequenceEqual(["mobile:qiangzhi", "card:anniversary-jie-xiantu"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryZhangSong.GeneralId),
                "The 界一将 gallery shows Zhang Song with the original portrait and shared phase-limited Qiangzhi.");

            model.GeneralGallerySearchText = "界陈群";
            var anniversaryChenQun = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-chen-qun");
            Program.Assert(anniversaryChenQun.Name == "界陈群·一将成名" && anniversaryChenQun.IsPlayable &&
                anniversaryChenQun.SeriesId == "boundary-fame" && anniversaryChenQun.HealthImages.Count == 3 &&
                anniversaryChenQun.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryChenQun.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary-chen-qun-mobile")?.LocalPath &&
                content.Generals[anniversaryChenQun.GeneralId].SkillIds.SequenceEqual(["card:anniversary-jie-pindi", "classic:faen"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryChenQun.GeneralId),
                "The 界一将 gallery lists Chen Qun with his turn-scoped Pindi, shared Faen, and existing portrait.");

            model.GeneralGallerySearchText = "界步练师";
            var anniversaryBuLianShi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-bu-lian-shi");
            Program.Assert(anniversaryBuLianShi.Name == "界步练师·一将成名" && anniversaryBuLianShi.IsPlayable &&
                anniversaryBuLianShi.HealthImages.Count == 3 && anniversaryBuLianShi.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryBuLianShi.GeneralId)?.LocalPath == GeneralArt.GetSkin("classic:bu-lian-shi")?.LocalPath &&
                content.Generals[anniversaryBuLianShi.GeneralId].SkillIds.SequenceEqual(["card:anniversary-jie-anxu", "card:anniversary-jie-zhuiyi"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryBuLianShi.GeneralId),
                "The 界一将 gallery lists Bu Lian Shi with the two anniversary skills and shared portrait.");

            model.GeneralGallerySearchText = "界关平";
            var boundaryGuanPing = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "boundary:guan-ping");
            var anniversaryGuanPing = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-guan-ping");
            Program.Assert(anniversaryGuanPing.Name == "界关平·一将成名" && anniversaryGuanPing.IsPlayable &&
                anniversaryGuanPing.HealthImages.Count == 4 && anniversaryGuanPing.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryGuanPing.GeneralId)?.LocalPath == GeneralArt.GetSkin(boundaryGuanPing.GeneralId)?.LocalPath &&
                content.Generals[anniversaryGuanPing.GeneralId].SkillIds.SequenceEqual(["card:anniversary-jie-longyin", "card:anniversary-jie-jiezhong"]) &&
                content.Generals[boundaryGuanPing.GeneralId].SkillIds.Contains("boundary:jieyong") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryGuanPing.GeneralId),
                "The 界一将 gallery shows both Guan Ping editions with the correct skills and existing portrait.");

            model.GeneralGallerySearchText = "界于禁";
            var anniversaryYuJin = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-yu-jin");
            Program.Assert(anniversaryYuJin.Name == "界于禁·一将成名" && anniversaryYuJin.IsPlayable &&
                anniversaryYuJin.HealthImages.Count == 4 && anniversaryYuJin.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(anniversaryYuJin.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary-yu-jin")?.LocalPath &&
                content.Generals[anniversaryYuJin.GeneralId].SkillIds.SequenceEqual(["card:anniversary-jie-zhenjun"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversaryYuJin.GeneralId),
                "The 界一将 gallery shows the four-HP Yu Jin with the anniversary Zhenjun and existing portrait.");

            model.GeneralGallerySearchText = "界钟繇";
            var jieZhongYao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-zhong-yao");
            Program.Assert(jieZhongYao.IsPlayable && jieZhongYao.SeriesId == "boundary-fame" && jieZhongYao.HealthImages.Count == 3 &&
                jieZhongYao.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(jieZhongYao.GeneralId)?.LocalPath == GeneralArt.GetSkin("zhong-yao")?.LocalPath &&
                content.Generals[jieZhongYao.GeneralId].SkillIds.SequenceEqual(["mobile:huomo", "classic:zuoding"]) &&
                jieZhongYao.Skills.Select(skill => skill.Name).SequenceEqual(["活墨", "佐定"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(jieZhongYao.GeneralId),
                "Jie Zhong Yao combines the per-name Huomo with the phase-wide Zuoding.");

            model.GeneralGallerySearchText = "界沮授";
            var jieJuShou = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:anniversary-jie-ju-shou");
            Program.Assert(jieJuShou.IsPlayable && jieJuShou.SeriesId == "boundary-fame" && jieJuShou.HealthImages.Count == 3 &&
                jieJuShou.Portrait.Image is BitmapSource &&
                GeneralArt.GetSkin(jieJuShou.GeneralId)?.LocalPath == GeneralArt.GetSkin("boundary-ju-shou")?.LocalPath &&
                content.Generals[jieJuShou.GeneralId].SkillIds.SequenceEqual(["card:anniversary-jie-jianying", "card:anniversary-jie-shibei"]) &&
                jieJuShou.Skills.Select(skill => skill.Name).SequenceEqual(["渐营", "矢北"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(jieJuShou.GeneralId),
                "Anniversary Jie Ju Shou has a separate playable edition with the shared portrait.");

            CheckJieEditions("界伏皇后", "boundary:fu-huang-hou", "card:anniversary-jie-fu-huang-hou", 3,
                ["boundary:zhuikong-current", "boundary:qiuyuan-current"],
                ["boundary:zhuikong-current", "card:anniversary-jie-qiuyuan"], ["惴恐", "求援"]);
            CheckJieEditions("界徐盛", "boundary:xu-sheng", "card:anniversary-jie-xu-sheng", 4,
                ["boundary:pojun"], ["card:anniversary-jie-pojun"], ["破军"]);

            model.GeneralGallerySearchText = "界曹植";
            CheckEdition("boundary:cao-zhi", "界曹植", "boundary-fame", "wei", 3, "boundary-cao-zhi",
                "boundary:luoying", "boundary:jiushi");
            CheckEdition("boundary:cao-zhi-mobile", "界曹植·移动版", "boundary-fame", "wei", 3, "boundary-cao-zhi-mobile",
                "boundary:luoying-mobile", "boundary:jiushi-mobile", "boundary:chengzhang-mobile");
            CheckEdition("card:anniversary-jie-cao-zhi", "界曹植·一将成名", "boundary-fame", "wei", 3, "boundary-cao-zhi",
                "classic:luoying", "card:anniversary-jie-jiushi");

            model.GeneralGallerySearchText = "界曹叡";
            CheckEdition("card:anniversary-jie-cao-rui", "界曹叡", "boundary-fame", "wei", 3, "classic:cao-rui",
                "classic:huituo", "card:anniversary-jie-mingjian", "classic:xingshuai");

            model.GeneralGallerySearchText = "界张春华";
            CheckEdition("card:anniversary-jie-zhang-chun-hua", "界张春华·一将成名", "boundary-fame", "wei", 3,
                "boundary-zhang-chun-hua", "card:anniversary-jie-jueqing", "classic:shangshi");

            model.GeneralGallerySearchText = "界刘封";
            CheckEdition("boundary:liu-feng", "界刘封", "boundary-fame", "shu", 4, "boundary-liu-feng",
                "boundary:xiansi", "boundary:qinling");
            CheckEdition("card:anniversary-jie-liu-feng", "界刘封·一将成名", "boundary-fame", "shu", 4,
                "boundary-liu-feng", "card:anniversary-jie-xiansi");

            model.GeneralGallerySearchText = "界刘谌";
            CheckEdition("card:anniversary-jie-liu-chen", "界刘谌", "boundary-fame", "shu", 4, "classic:liu-chen",
                "card:anniversary-jie-zhanjue", "card:anniversary-jie-qinwang");
            Program.Assert(content.Skills["card:anniversary-jie-qinwang"].Tags.HasFlag(SkillTag.Lord),
                "Jie Liu Chen's Qinwang is a lord skill.");

            model.SelectGeneralGallerySeriesCommand.Execute("boundary");
            model.GeneralGallerySearchText = "界蔡邕";
            CheckEdition("card:jie-cai-yong", "界蔡邕", "boundary", "qun", 3, "cai-yong",
                "card:jie-bizhuan", "card:jie-tongbo");
            model.GeneralGallerySearchText = "界SP黄月英";
            CheckEdition("card:jie-sp-huang-yueying", "界SP黄月英", "boundary", "qun", 3, "ol:huang-yueying-sp",
                "card:jie-sp-jiqiao", "card:jie-sp-linglong");
            model.GeneralGallerySearchText = "界SP太史慈";
            CheckEdition("card:jie-sp-taishi-ci", "界SP太史慈", "boundary", "qun", 4, "taishi-ci", "card:jie-sp-jixu");
            model.GeneralGallerySearchText = "界张梁";
            CheckEdition("card:jie-zhang-liang", "界张梁", "boundary", "qun", 4, "shanhe:s5-zhang-liang-2656",
                "card:jie-jijun", "card:jie-fangtong");
            model.GeneralGallerySearchText = "界诸葛瞻";
            CheckEdition("card:jie-zhuge-zhan", "界诸葛瞻", "boundary", "shu", 3, "zhuge-zhan",
                "card:jie-zuilun", "card:jie-fuyin");
            model.GeneralGallerySearchText = "界杜畿";
            CheckEdition("card:jie-du-ji", "界杜畿", "boundary", "wei", 3, null,
                "card:jie-andong", "card:jie-yingshi");

            model.GeneralGallerySearchText = "界司马朗";
            CheckEdition("card:anniversary-jie-sima-lang", "界司马朗", "boundary", "wei", 3, "ol-sima-lang",
                "card:anniversary-jie-junbing", "card:anniversary-jie-quji");

            model.GeneralGallerySearchText = "界孙登";
            CheckEdition("card:anniversary-jie-sun-deng", "界孙登", "boundary", "wu", 4, "classic:sun-deng",
                "card:anniversary-jie-kuangbi");

            GeneralGalleryEntryViewModel CheckEdition(string id, string name, string series, string faction, int hp,
                string? portraitKey, params string[] skillIds)
            {
                var entry = model.GeneralGalleryEntries.Single(item => item.GeneralId == id);
                Program.Assert(entry.Name == name && entry.IsPlayable && entry.SeriesId == series && entry.FactionId == faction &&
                    entry.HealthImages.Count == hp && (portraitKey is null || entry.Portrait.Image is BitmapSource &&
                        GeneralArt.GetSkin(portraitKey) is { } portrait && GeneralArt.GetSkin(id)?.LocalPath == portrait.LocalPath) &&
                    content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(id) &&
                    content.Generals[id].SkillIds.SequenceEqual(skillIds) &&
                    entry.Skills.Select(skill => (skill.Name, skill.Description))
                        .SequenceEqual(skillIds.Select(content.GetSkill).Select(skill => (skill.Name, skill.Description))),
                    $"{name} appears as a playable {series} edition with the expected faction, health, portrait and skills.");
                return entry;
            }

            void CheckJieEditions(string name, string originalId, string anniversaryId, int hp,
                string[] originalSkills, string[] anniversarySkills, string[] skillNames)
            {
                model.GeneralGallerySearchText = name;
                var original = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == originalId);
                var anniversary = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == anniversaryId);
                Program.Assert(anniversary.Name == name + "·一将成名" &&
                    content.Generals[originalId].SkillIds.SequenceEqual(originalSkills) &&
                    content.Generals[anniversaryId].SkillIds.SequenceEqual(anniversarySkills) &&
                    GeneralArt.GetSkin(originalId) is { } portrait &&
                    GeneralArt.GetSkin(anniversaryId)?.LocalPath == portrait.LocalPath &&
                    new[] { original, anniversary }.All(entry => entry.IsPlayable && entry.SeriesId == "boundary-fame" &&
                        entry.HealthImages.Count == hp && entry.Portrait.Image is BitmapSource &&
                        entry.Skills.Select(skill => skill.Name).SequenceEqual(skillNames) &&
                        content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(entry.GeneralId)),
                    $"Both {name} editions are selectable in 界一将 with their own skills and shared local portrait.");
            }

            model.SelectGeneralGallerySeriesCommand.Execute("all");
            model.GeneralGallerySearchText = "步骘";
            CheckEdition("card:mini-bu-zhi", "步骘·小程序", "other", "wu", 3, "ol-bu-zhi",
                "card:mini-hongde", "card:mini-dingpan");
            model.GeneralGallerySearchText = "甘夫人";
            CheckEdition("card:gan-fu-ren", "甘夫人", "sp", "shu", 3, null, "card:shushen", "card:shenzhi");
            model.GeneralGallerySearchText = "蒋钦";
            CheckEdition("card:jiang-qin", "蒋钦", "sp", "wu", 4, null, "card:shangyi", "card:niaoxiang");
            model.GeneralGallerySearchText = "纪灵";
            CheckEdition("card:ji-ling", "纪灵", "sp", "qun", 4, null, "card:shuangren");
            model.GeneralGallerySearchText = "蒋琬费祎";
            CheckEdition("card:jiang-wan-fei-yi", "蒋琬费祎", "sp", "shu", 3, null, "card:shengxi", "card:shoucheng");
            model.GeneralGallerySearchText = "马腾";
            CheckEdition("card:ma-teng", "马腾", "sp", "qun", 4, null, "classic:mashu", "card:xiongyi");
            model.GeneralGallerySearchText = "雷铜";
            CheckEdition("card:lei-tong", "雷铜", "sp", "shu", 4, null, "card:kuiji");
            model.GeneralGallerySearchText = "陈武董袭";
            CheckEdition("card:chen-wu-dong-xi", "陈武董袭", "sp", "wu", 4, null, "card:duanxie", "card:fenming");
            model.GeneralGallerySearchText = "糜夫人";
            CheckEdition("card:mi-fu-ren", "糜夫人", "sp", "shu", 3, null, "card:guixiu", "card:cunsi");
            model.GeneralGallerySearchText = "李傕郭汜";
            CheckEdition("card:li-jue-guo-si", "李傕郭汜", "sp", "qun", 4, null, "card:xiongsuan");
            model.GeneralGallerySearchText = "臧霸";
            CheckEdition("card:zang-ba", "臧霸", "sp", "wei", 4, null, "card:hengjiang");
            model.GeneralGallerySearchText = "吴普";
            CheckEdition("card:wu-pu", "吴普", "sp", "qun", 4, null, "card:duanti", "card:shicao");
            model.GeneralGallerySearchText = "宗预";
            CheckEdition("card:zong-yu", "宗预", "sp", "shu", 3, null, "card:qiao", "card:chengshang");
            model.GeneralGallerySearchText = "公孙度";
            CheckEdition("card:gongsun-du", "公孙度", "sp", "qun", 4, null, "card:zhenze", "card:anliao");
            model.GeneralGallerySearchText = "陈珪";
            CheckEdition("card:chen-gui", "陈珪", "sp", "qun", 3, null, "card:yingtu", "card:congshi");
            model.GeneralGallerySearchText = "张闿";
            CheckEdition("card:zhang-kai", "张闿", "sp", "qun", 4, null, "card:xiangshu");
            model.GeneralGallerySearchText = "卫温诸葛直";
            CheckEdition("card:wei-wen-zhuge-zhi", "卫温诸葛直", "sp", "wu", 4, null, "card:fuhai");
            model.GeneralGallerySearchText = "张嫙";
            CheckEdition("card:zhang-xuan", "张嫙", "sp", "wu", 4, null, "card:tongli", "card:shezang");
            model.GeneralGallerySearchText = "向朗";
            CheckEdition("card:xiang-lang", "向朗", "sp", "shu", 3, null, "card:kanji", "card:qianzheng");
            model.GeneralGallerySearchText = "赵昂";
            CheckEdition("card:zhao-ang", "赵昂", "sp", "wei", 4, null, "card:zhongjie", "card:sushou");
            model.GeneralGallerySearchText = "卞玥";
            CheckEdition("card:bian-yue", "卞玥", "sp", "wei", 3, null, "card:bizu", "card:wuxie");
            model.GeneralGallerySearchText = "孔融";
            CheckEdition("card:kong-rong", "孔融", "sp", "qun", 3, null, "card:mingshi", "card:lirang");
            model.GeneralGallerySearchText = "田丰";
            CheckEdition("card:tian-feng", "田丰", "sp", "qun", 3, null, "card:sijian", "card:suishi");
            model.GeneralGallerySearchText = "蔡瑁张允";
            CheckEdition("card:cai-mao-zhang-yun", "蔡瑁张允", "sp", "wei", 4, null, "card:lianzhou", "card:jinglan");
            model.GeneralGallerySearchText = "董承";
            CheckEdition("card:dong-cheng", "董承", "sp", "qun", 4, null, "card:xuezhao");
            model.GeneralGallerySearchText = "SP太史慈";
            CheckEdition("card:sp-taishi-ci", "SP太史慈", "sp", "qun", 4, "taishi-ci", "card:sp-jixu");

            model.GeneralGallerySearchText = "刘谌";
            CheckEdition("classic:liu-chen", "刘谌", "fame", "shu", 4, "liu-chen", "classic:zhanjue", "classic:qinwang");

            model.GeneralGallerySearchText = "司马朗";
            CheckEdition("ol:sima-lang", "司马朗", "other", "wei", 3, "ol-sima-lang", "ol:junbing", "ol:quji");

            model.GeneralGallerySearchText = "孙登";
            CheckEdition("classic:sun-deng", "孙登", "fame", "wu", 4, "sun-deng", "classic:kuangbi");

            model.GeneralGallerySearchText = "司马孚";
            var simaFu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:sima-fu");
            Program.Assert(simaFu.IsPlayable && simaFu.HealthImages.Count == 3 &&
                simaFu.Skills.Select(skill => skill.Name).SequenceEqual(["蹒襄", "臣节"]) &&
                content.Generals[simaFu.GeneralId].SkillIds.SequenceEqual(["card:panxiang", "card:chenjie"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(simaFu.GeneralId),
                "The existing Sima Fu entry has both Panxiang and its locked death trigger.");
            var anniversarySimaFu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "anniversary:sima-fu");
            Program.Assert(anniversarySimaFu.IsPlayable && anniversarySimaFu.HealthImages.Count == 3 &&
                anniversarySimaFu.Skills.Select(skill => skill.Name).SequenceEqual(["备预", "督持"]) &&
                content.Generals[anniversarySimaFu.GeneralId].CharacterId == content.Generals[simaFu.GeneralId].CharacterId &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(anniversarySimaFu.GeneralId),
                "Sima Fu's anniversary edition keeps its own skills under the same historical character.");

            model.GeneralGallerySearchText = "段巧笑";
            var duanQiaoXiao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:duan-qiao-xiao");
            Program.Assert(duanQiaoXiao.IsPlayable &&
                content.Generals[duanQiaoXiao.GeneralId].SkillIds.SequenceEqual(["card:huayi", "card:caizhuang"]) &&
                duanQiaoXiao.Skills.Any(skill => skill.Name == "彩妆") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(duanQiaoXiao.GeneralId),
                "Duan Qiao Xiao's roster entry exposes both original skills.");

            model.GeneralGallerySearchText = "陈泰";
            var chenTai = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:chen-tai");
            Program.Assert(chenTai.IsPlayable && chenTai.SeriesId == "sp" && chenTai.HealthImages.Count == 4 &&
                content.Generals[chenTai.GeneralId].SkillIds.SequenceEqual(["card:jiuxian", "card:shenyong"]) &&
                chenTai.Skills.Select(skill => skill.Name).SequenceEqual(["救陷", "沉勇"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(chenTai.GeneralId),
                "Chen Tai's SP roster entry exposes both 2023 skills and is selectable in classic identity.");

            foreach (var (id, name, otherId, other) in new[]
                { ("card:wang-yue", "王悦", "card:mingluan", "鸣鸾"), ("card:wang-tao", "王桃", "card:yaopei", "摇佩") })
            {
                model.GeneralGallerySearchText = name;
                var entry = model.GeneralGalleryEntries.Single(general => general.GeneralId == id);
                Program.Assert(entry.IsPlayable && entry.SeriesId == "sp" && entry.HealthImages.Count == 3 &&
                    content.Generals[id].SkillIds.SequenceEqual(["card:huguan", otherId]) &&
                    entry.Skills.Select(skill => skill.Name).SequenceEqual(["护关", other]) &&
                    content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(id),
                    $"{name} shares Huguan and carries her own second skill in classic identity.");
            }
            model.GeneralGallerySearchText = "张辽";
            var jiZhangLiao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:ji-zhang-liao");
            Program.Assert(jiZhangLiao.IsPlayable && jiZhangLiao.HealthImages.Count == 4 &&
                jiZhangLiao.Skills.Select(skill => skill.Name).SequenceEqual(["冲垒", "荡势", "合御"]) &&
                model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "classic:zhang-liao").Skills
                    .Any(skill => skill.Name == "突袭") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(jiZhangLiao.GeneralId),
                "Ji Zhang Liao and classic Zhang Liao coexist with independent skills.");
            model.GeneralGallerySearchText = "乐进";
            var jiYueJin = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:ji-yue-jin");
            Program.Assert(jiYueJin.IsPlayable && jiYueJin.HealthImages.Count == 4 &&
                jiYueJin.Skills.Select(skill => skill.Name).SequenceEqual(["陷坚", "折锐", "合御"]) &&
                model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:yue-jin").Skills
                    .Any(skill => skill.Name == "骁果") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(jiYueJin.GeneralId),
                "Ji Yue Jin and OL Yue Jin keep separate skills.");
            model.GeneralGallerySearchText = "李典";
            var jiLiDian = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:ji-li-dian");
            Program.Assert(jiLiDian.IsPlayable && jiLiDian.HealthImages.Count == 3 &&
                jiLiDian.Skills.Select(skill => skill.Name).SequenceEqual(["断津", "慨公", "合御"]) &&
                model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:li-dian").Skills
                    .Any(skill => skill.Name == "忘隙") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(jiLiDian.GeneralId),
                "Ji Li Dian and the ordinary mobile edition keep their own skills.");
            model.GeneralGallerySearchText = "孙策";
            var mobileSpSunCe = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:sp-sun-ce");
            Program.Assert(mobileSpSunCe.IsPlayable && mobileSpSunCe.HealthImages.Count == 4 &&
                mobileSpSunCe.Skills.Select(skill => skill.Name).SequenceEqual(["连讨"]) &&
                model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:sun-ce").Skills
                    .Any(skill => skill.Name == "激昂") &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(mobileSpSunCe.GeneralId),
                "Mobile SP Sun Ce is a distinct playable general alongside the ordinary mobile edition.");
            model.GeneralGallerySearchText = "孟达";
            var mobileMengDa = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:meng-da");
            Program.Assert(mobileMengDa.IsPlayable && mobileMengDa.HealthImages.Count == 4 &&
                mobileMengDa.Skills.Select(skill => skill.Name).SequenceEqual(["积戾", "恃术"]) &&
                model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:meng-da").Skills
                    .Select(skill => skill.Name).SequenceEqual(["苟得"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(mobileMengDa.GeneralId),
                "Meng Da retains his distinct mobile and OL skills in classic identity.");
            model.GeneralGallerySearchText = "司马伷";
            var mobileSimaZhou = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:sima-zhou");
            Program.Assert(mobileSimaZhou.IsPlayable && mobileSimaZhou.HealthImages.Count == 4 &&
                mobileSimaZhou.Skills.Select(skill => skill.Name).SequenceEqual(["避锋", "宿望"]) &&
                model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:sima-zhou").Skills
                    .Select(skill => skill.Name).SequenceEqual(["才望", "纳降"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(mobileSimaZhou.GeneralId),
                "Searching Sima Zhou keeps both rulesets distinct and the mobile edition playable.");
            model.GeneralGallerySearchText = "星王朗";
            var starWangLang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:star-wang-lang");
            Program.Assert(starWangLang.IsPlayable && starWangLang.HealthImages.Count == 4 &&
                starWangLang.Skills.Select(skill => skill.Name).SequenceEqual(["负隅", "瞻势"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(starWangLang.GeneralId),
                "Mobile Star Wang Lang has the two mobile star skills in classic identity.");

            model.GeneralGallerySearchText = "星马岱";
            var starMaDai = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:star-ma-dai");
            Program.Assert(starMaDai.IsPlayable && starMaDai.HealthImages.Count == 4 &&
                starMaDai.Skills.Select(skill => skill.Name).SequenceEqual(["隐锋", "陇骁", "决仇", "马术"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(starMaDai.GeneralId),
                "Mobile Star Ma Dai is a separate playable general with the existing Mashu.");

            model.GeneralGallerySearchText = "刘晔";
            var liuYe = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:liu-ye");
            Program.Assert(liuYe.IsPlayable && liuYe.HealthImages.Count == 3 &&
                liuYe.Skills.Select(skill => skill.Name).SequenceEqual(["平垣", "料意"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(liuYe.GeneralId),
                "OL Liu Ye has two printed skills independent of his equipment and Guandu version.");

            model.GeneralGallerySearchText = "皇甫嵩";
            var huangfuSong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:huangfu-song");
            Program.Assert(huangfuSong.IsPlayable && huangfuSong.HealthImages.Count == 4 &&
                huangfuSong.Skills.Select(skill => skill.Name).SequenceEqual(["焰靖", "奋钺"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(huangfuSong.GeneralId) &&
                model.GeneralGalleryEntries.Any(entry => entry.GeneralId == "wumiao:huangfu-song"),
                "OL Huangfu Song and Wu Huangfu Song remain distinct playable variants.");

            model.GeneralGallerySearchText = "张曼成";
            var zhangManCheng = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:zhang-man-cheng");
            Program.Assert(zhangManCheng.IsPlayable && zhangManCheng.HealthImages.Count == 4 &&
                zhangManCheng.Skills.Select(skill => skill.Name).SequenceEqual(["狂信", "雷噬"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(zhangManCheng.GeneralId),
                "OL Zhang Man Cheng and both classic skills are in the identity pool.");

            model.GeneralGallerySearchText = "曹金玉";
            var caoJinYu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:cao-jin-yu");
            Program.Assert(caoJinYu.IsPlayable && caoJinYu.HealthImages.Count == 3 &&
                caoJinYu.Skills.Select(skill => skill.Name).SequenceEqual(["春晖", "夏晟", "秋暮"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(caoJinYu.GeneralId),
                "OL Cao Jin Yu has her three classic skills in the identity pool.");

            model.GeneralGallerySearchText = "闪刘宏";
            var shanLiuHong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "shan:liu-hong");
            Program.Assert(shanLiuHong.IsPlayable && shanLiuHong.HealthImages.Count == 4 &&
                shanLiuHong.Skills.Select(skill => skill.Name).SequenceEqual(["朝争", "甚宠", "聚敛"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(shanLiuHong.GeneralId),
                "Shan Liu Hong owns three printed skills and keeps both bestowed skills separate.");

            model.GeneralGallerySearchText = "闪朱儁";
            var shanZhuJun = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "shan:zhu-jun");
            Program.Assert(shanZhuJun.IsPlayable && shanZhuJun.HealthImages.Count == 4 &&
                shanZhuJun.Skills.Select(skill => skill.Name).SequenceEqual(["分敌", "拒降"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(shanZhuJun.GeneralId),
                "Shan Zhu Jun keeps his own skills alongside the original Zhu Jun.");

            model.GeneralGallerySearchText = "谋张让";
            var mouZhangRang = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mou:zhang-rang");
            Program.Assert(mouZhangRang.IsPlayable && mouZhangRang.HealthImages.Count == 3 &&
                mouZhangRang.Skills.Select(skill => skill.Name).SequenceEqual(["赂存", "蜕生"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(mouZhangRang.GeneralId),
                "Mou Zhang Rang belongs to the classic pool with Lucun and Tuisheng.");

            model.GeneralGallerySearchText = "族陆郁生";
            var clanLuYuSheng = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "clan:lu-yu-sheng");
            Program.Assert(clanLuYuSheng.IsPlayable && clanLuYuSheng.HealthImages.Count == 3 &&
                clanLuYuSheng.Skills.Select(skill => skill.Name).SequenceEqual(["拾昔", "坚白", "泽烈"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(clanLuYuSheng.GeneralId),
                "Clan Lu Yu Sheng has her own skills and the shared Wu commandery clan skill.");

            model.GeneralGallerySearchText = "族荀灌";
            var xunGuan = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "clan:xun-guan");
            Program.Assert(xunGuan.IsPlayable && xunGuan.HealthImages.Count == 3 &&
                xunGuan.Skills.Select(skill => skill.Name).SequenceEqual(["遁迹", "云影", "蹈节"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(xunGuan.GeneralId),
                "Clan Xun Guan shares Daojie with her clan in classic identity.");

            model.GeneralGallerySearchText = "王皑";
            var wangAi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:wang-ai");
            Program.Assert(wangAi.IsPlayable && wangAi.HealthImages.Count == 4 &&
                wangAi.Skills.Select(skill => skill.Name).SequenceEqual(["勤励"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(wangAi.GeneralId),
                "OL Wang Ai is playable with Qinli in classic identity.");

            model.GeneralGallerySearchText = "裴秀";
            var peiXiu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:pei-xiu");
            Program.Assert(peiXiu.IsPlayable && peiXiu.SeriesId == "other" && peiXiu.HealthImages.Count == 3 &&
                peiXiu.Skills.Select(skill => skill.Name).SequenceEqual(["行图", "爵制"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(peiXiu.GeneralId),
                "Mobile Pei Xiu has Xingtu and Juezhi in the classic identity pool.");
            var olPeiXiu = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "ol:pei-xiu");
            Program.Assert(olPeiXiu.IsPlayable && olPeiXiu.SeriesId == "other" && olPeiXiu.HealthImages.Count == 4 &&
                olPeiXiu.Skills.Select(skill => skill.Name).SequenceEqual(["茂著", "尽览", "采风"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(olPeiXiu.GeneralId),
                "OL Pei Xiu retains his three map skills alongside the separate mobile edition.");

            model.GeneralGallerySearchText = "崔琰毛玠";
            var cuiMao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:cui-yan-mao-jie");
            Program.Assert(cuiMao.IsPlayable && cuiMao.SeriesId == "other" && cuiMao.HealthImages.Count == 3 &&
                cuiMao.Skills.Select(skill => skill.Name).SequenceEqual(["征辟", "奉迎"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(cuiMao.GeneralId),
                "The mobile Cui Yan and Mao Jie pair has its two identity skills in the classic pool.");

            model.GeneralGallerySearchText = "彻里吉";
            var cheLiJi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:che-li-ji");
            Program.Assert(cheLiJi.IsPlayable && cheLiJi.SeriesId == "other" && cheLiJi.HealthImages.Count == 4 &&
                cheLiJi.Skills.Select(skill => skill.Name).SequenceEqual(["驱乘", "羌勇"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(cheLiJi.GeneralId),
                "Mobile Che Li Ji is playable with both locked skills in the classic identity pool.");

            model.GeneralGallerySearchText = "苏越";
            var suYue = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:su-yue");
            Program.Assert(suYue.IsPlayable && suYue.SeriesId == "other" && suYue.HealthImages.Count == 4 &&
                suYue.Skills.Select(skill => skill.Name).SequenceEqual(["筑殿"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(suYue.GeneralId),
                "Mobile Su Yue starts with Zhudian alone in the classic identity pool.");

            model.GeneralGallerySearchText = "邴原";
            var bingYuan = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:bing-yuan");
            Program.Assert(bingYuan.IsPlayable && bingYuan.SeriesId == "other" && bingYuan.HealthImages.Count == 3 &&
                bingYuan.Skills.Select(skill => skill.Name).SequenceEqual(["秉德", "清滔"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(bingYuan.GeneralId),
                "Mobile Bing Yuan is playable with Bingde and Qingtao in the classic identity pool.");

            model.GeneralGallerySearchText = "费曜";
            var feiYao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:fei-yao");
            Program.Assert(feiYao.IsPlayable && feiYao.SeriesId == "sp" && feiYao.HealthImages.Count == 4 &&
                feiYao.Skills.Select(skill => skill.Name).SequenceEqual(["镇锋"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(feiYao.GeneralId),
                "Fei Yao is playable with Zhenfeng in the classic identity pool.");

            model.GeneralGallerySearchText = "董绾";
            var dongWan = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:dong-wan");
            Program.Assert(dongWan.IsPlayable && dongWan.SeriesId == "sp" && dongWan.HealthImages.Count == 3 &&
                dongWan.Skills.Select(skill => skill.Name).SequenceEqual(["生妒", "介绫"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(dongWan.GeneralId),
                "Dong Wan is playable with Shengdu and Jieling in the classic identity pool.");

            model.GeneralGallerySearchText = "曹安民";
            var caoAnMin = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:cao-an-min");
            Program.Assert(caoAnMin.IsPlayable && caoAnMin.SeriesId == "sp" && caoAnMin.HealthImages.Count == 4 &&
                caoAnMin.Skills.Select(skill => skill.Name).SequenceEqual(["险卫"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(caoAnMin.GeneralId),
                "Cao Anmin is playable with Xianwei in the classic identity pool.");

            model.GeneralGallerySearchText = "卞喜";
            var bianXi = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:bian-xi");
            Program.Assert(bianXi.IsPlayable && bianXi.SeriesId == "sp" && bianXi.HealthImages.Count == 4 &&
                bianXi.Skills.Select(skill => skill.Name).SequenceEqual(["钝袭"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(bianXi.GeneralId),
                "Bian Xi is playable with Dunxi in the classic identity pool.");

            model.GeneralGallerySearchText = "薛灵芸";
            var xue = model.GeneralGalleryEntries.Single(general => general.GeneralId == "card:xue-ling-yun");
            Program.Assert(xue.IsPlayable && xue.SeriesId == "sp" && xue.HealthImages.Count == 3 &&
                xue.Skills.Select(skill => skill.Name).SequenceEqual(["霞泪", "暗织"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(xue.GeneralId),
                "Xue Lingyun is playable with Xialei and Anzhi.");

            model.GeneralGallerySearchText = "吴班";
            var wuBan = model.GeneralGalleryEntries.Single(general => general.GeneralId == "card:wu-ban");
            Program.Assert(wuBan.IsPlayable && wuBan.SeriesId == "sp" && wuBan.HealthImages.Count == 4 &&
                wuBan.Skills.Select(skill => skill.Name).SequenceEqual(["诱战"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(wuBan.GeneralId),
                "Wu Ban appears in SP and the classic identity roster with Youzhan.");

            model.GeneralGallerySearchText = "郤正";
            var xiZheng = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:xi-zheng");
            Program.Assert(xiZheng.IsPlayable && xiZheng.SeriesId == "sp" && xiZheng.HealthImages.Count == 3 &&
                content.Generals[xiZheng.GeneralId].SkillIds.SequenceEqual(["card:danyi", "card:wencan"]) &&
                xiZheng.Skills.Select(skill => skill.Name).SequenceEqual(["耽意", "文灿"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(xiZheng.GeneralId),
                "Xi Zheng's SP roster entry exposes both 2024 skills and is selectable in classic identity.");

            model.GeneralGallerySearchText = "骆统";
            var luoTong = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:luo-tong");
            Program.Assert(luoTong.IsPlayable && luoTong.SeriesId == "sp" && luoTong.HealthImages.Count == 3 &&
                content.Generals[luoTong.GeneralId].SkillIds.SequenceEqual(["card:jinjian", "card:renzheng"]) &&
                content.Skills["card:renzheng"].Tags.HasFlag(SkillTag.Locked) &&
                luoTong.Skills.Select(skill => skill.Name).SequenceEqual(["进谏", "仁政"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(luoTong.GeneralId),
                "Luo Tong's SP roster entry exposes both classic skills and the three-HP profile.");

            model.GeneralGallerySearchText = "陈矫";
            var chenJiao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "card:chen-jiao");
            var shiChenJiao = model.GeneralGalleryEntries.Single(entry => entry.GeneralId == "mobile:shi-chen-jiao");
            Program.Assert(chenJiao.IsPlayable && chenJiao.SeriesId == "sp" && chenJiao.HealthImages.Count == 3 &&
                chenJiao.Skills.Select(skill => skill.Name).SequenceEqual(["协守", "清严", "弃子"]) &&
                shiChenJiao.Skills.Select(skill => skill.Name).SequenceEqual(["清严", "策断"]) &&
                content.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(chenJiao.GeneralId),
                "The gallery shows both Chen Jiao editions with their respective skills, and classic identity includes the SP edition.");

            timer.Restart();
            model.GeneralGallerySearchText = firstEntry.Name;
            Program.Render(panel, 1440, 900, null);
            timer.Stop();
            var filterMs = timer.Elapsed.TotalMilliseconds;
            Console.WriteLine($"Gallery search and render: {filterMs:F1} ms.");
            var filtered = model.GeneralGalleryEntries.ToArray();
            Program.Assert(filtered.Contains(firstEntry) && Portraits().All(button => filtered.Contains(button.DataContext)),
                "Filtering must replace recycled rows without retaining a previous result.");
            model.SelectGeneralGalleryEntryCommand.Execute(firstEntry);
            Program.Render(panel, 1440, 900, null);
            var detailImage = (Image)panel.FindName("SelectedGeneralPortraitImage");
            Program.Assert(ReferenceEquals(detailImage.Source, firstEntry.Portrait.Image) &&
                detailImage.Source is BitmapSource fullImage && fullImage.PixelWidth > 256,
                "Details must retain the original high resolution artwork.");
            if (firstEntry.Skins.FirstOrDefault(skin => skin.Id != firstEntry.Portrait.SkinId) is { } alternate)
            {
                model.SelectGeneralSkinCommand.Execute(alternate);
                Program.Render(panel, 1440, 900, null);
                Program.Assert(firstEntry.Portrait.SkinId == alternate.Id &&
                    !ReferenceEquals(firstEntry.Portrait.ThumbnailBrush, thumbnail) &&
                    ReferenceEquals(detailImage.Source, firstEntry.Portrait.Image),
                    "Changing skin must refresh the shared thumbnail and detail artwork.");
            }
            model.CloseGeneralGalleryDetailsCommand.Execute(null);
            model.GeneralGallerySearchText = "unmatched-gallery-search";
            Program.Render(panel, 1440, 900, null);
            Program.Assert(model.HasNoGeneralGalleryResults && Portraits().Length == 0,
                "Empty search results must retire every previous portrait.");
            model.ClearGeneralGalleryFiltersCommand.Execute(null);
            foreach (var width in new[] { 1120, 1920, 1440 })
            {
                Program.Render(panel, width, 900, null);
                var portraits = Portraits();
                var lefts = portraits.Select(button => button.TransformToAncestor(panel).Transform(new Point()).X)
                    .Distinct().ToArray();
                Program.Assert(portraits.Length is > 0 and <= 64 && lefts.Max() + 136 <= width,
                    "Resizing the viewport must reflow virtual rows without clipping or expanding the whole catalogue.");
            }
            Program.Render(panel, 1440, 900, Path.Combine(output, "general-gallery-visible-rows.png"));
            File.WriteAllText(Path.Combine(output, "general-gallery-performance.json"),
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    coldMs, reopenMs, filterMs, realizedPortraits = count,
                    total = model.GeneralGalleryEntries.Count, managedBytes = bytes
                }));
            Program.Assert(Program.Engine(model).Revision == revision, "Gallery browsing must not advance the match.");
        }
        finally { panel.DataContext = null; }

        Button[] Portraits() => Program.Find<Button>(panel)
            .Where(button => button.DataContext is GeneralGalleryEntryViewModel).ToArray();
    }
}
