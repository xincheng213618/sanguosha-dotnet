import { expect, test, type Page } from '@playwright/test'
import { action, card, room } from './fixtures'
import type { RoomInput, RoomView, WushuangShopOffer } from '../src/game/protocol'

function product(slot: number, name: string, data: Partial<WushuangShopOffer>): WushuangShopOffer {
  return {id:'wushuang:0:2:' + slot + ':offer', kind:'Tactic', requiredLevel:1, quality:2, name,
    skillId:null, tacticId:null, cardKind:null, cost:0, description:name + '说明', ...data}
}

const slash = product(0,'杀',{kind:'Card',cardKind:'Slash',cardSuit:'Club',cardRank:1})
const skill = product(1,'制衡',{kind:'Skill',skillId:'zhiheng',cost:3})
const tactic = product(2,'眼线',{tacticId:2005,cost:1})
const weapon = product(3,'诸葛连弩',{kind:'Card',cardKind:'Crossbow',cardSuit:'Diamond',cardRank:11})
const buy = (id: string, item: WushuangShopOffer, replaceSkillId?: string) =>
  action(id,'BuyWushuangOffer',[],[],{offerId:item.id,replaceSkillId})

function market() {
  const view = room([
    buy('take',slash),buy('learn',skill),buy('gain',tactic),buy('equip',weapon),
    action('lock','ToggleWushuangShopLock'),action('roll','RerollWushuangShop'),action('end','FinishWushuangShop'),
  ],'ProgramTrigger')
  Object.assign(view.room,{id:'891246',modeId:'wushuang:solo',modeName:'单骑无双',capacity:2,ai:0})
  view.shopRemainingMilliseconds = 19500
  view.game!.players[0].skills = [
    {id:'wusheng',name:'武圣',description:'转化为杀'},
    {id:'rende',name:'仁德',description:'交给其他角色'},
    {id:'paoxiao',name:'咆哮',description:'无次数限制'},
  ]
  view.game!.wushuang = {
    seat:0, level:1, experience:0, experienceToNextLevel:0, tokens:4, extraSkillIds:[], tacticIds:[],
    offers:[slash,skill,tactic,weapon], purchasedOffers:[], canShop:true, canPreview:false,
    rerollCost:1, levelUpCost:0, remainingMilliseconds:875000, revision:2, firstNormalSeat:0,
    extraSkillCapacity:2, freeRerolls:0, replaceableOriginalSkillIds:[], phase:'Shopping', windowId:1, isLocked:false,
  }
  return view
}

function resume(view: RoomView) {
  const game = view.game!
  Object.assign(game.wushuang!,{phase:'Closed',canShop:false,canPreview:true})
  game.pendingDecision!.kind = 'PlayCard'
  view.actions = [action('continue','EndPlay')]
  delete view.shopRemainingMilliseconds
}

async function connect(page: Page, view: RoomView, accept = (_id: string) => resume(view)) {
  const sent: RoomInput[] = []
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(roomId => {
    sessionStorage.setItem('card.seat',JSON.stringify({roomId,seat:0,token:'f'.repeat(64)}))
    localStorage.setItem('card.profile',JSON.stringify({effects:false,sounds:false}))
  },view.room.id)
  const url = '**/api/rooms/' + view.room.id
  await page.route(url, route => route.fulfill({json:view}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route(url + '/input',async route => {
    const input: RoomInput = route.request().postDataJSON()
    sent.push(input)
    const game = view.game!
    view.version++
    game.pendingDecision!.revision = ++game.revision
    game.pendingDecision!.promptId.value++
    accept(input.actionId)
    await route.fulfill({json:{accepted:true,view}})
  })
  await page.goto('/')
  return sent
}

test('预览前后的普通杀仍选中同一张牌、同一目标，只确认一次',async ({page}) => {
  const view = market()
  resume(view)
  view.actions.unshift(action('attack','Slash',[1],[1]))
  const sent = await connect(page,view)
  const hand = page.locator('.hand-card[data-card-id="1"]')
  const target = page.locator('.station .fighter .face')
  await hand.click()
  await expect(target).toHaveAttribute('aria-pressed','true')
  await page.getByRole('button',{name:'商店预览'}).click()
  await expect(page.getByRole('region',{name:'商店预览'})).toBeVisible()
  await page.keyboard.press('Enter')
  await page.keyboard.press('2')
  await page.keyboard.press('Escape')
  await expect(hand).toHaveAttribute('aria-pressed','true')
  await expect(target).toHaveAttribute('aria-pressed','true')
  expect(sent).toHaveLength(0)
  await page.locator('.decision .actions .primary').click()
  await expect.poll(() => sent.map(s => s.actionId)).toEqual(['attack'])
})

test('收起后可查看武将，返回仍按房间倒计时，Esc 不结束购买',async ({page}) => {
  await page.clock.install()
  const view = market()
  const sent = await connect(page,view)
  await page.getByRole('button',{name:'收起商店'}).press('l')
  await page.getByRole('button',{name:'关闭战报'}).click()
  await expect(page.locator('.ws-shop')).toBeVisible()
  await page.getByRole('button',{name:'收起商店'}).click()
  const resumeShop = page.locator('.ws-restore')
  await expect(resumeShop).toBeVisible()
  await expect(page.locator('.dock')).not.toHaveAttribute('inert','')
  await page.clock.fastForward(5100)
  await expect(resumeShop).toContainText(/0:1[345]/)
  await page.keyboard.press('Escape')
  await expect(page.getByLabel('当前商店剩余时间')).toContainText(/0:1[345]/)
  await expect(page.locator('.dock')).toHaveAttribute('inert','')
  expect(sent).toHaveLength(0)
})

test('竖屏收起商店后仍能点回，战法和返回按钮各自可见',async ({page}) => {
  await page.setViewportSize({width:390,height:844})
  const view = market()
  view.game!.players[0].wushuangTacticIds = [2008,2132,2227,2167,2122,2164,2133]
  view.game!.wushuang!.tacticIds = view.game!.players[0].wushuangTacticIds
  const sent = await connect(page,view)
  await page.getByRole('button',{name:'收起商店'}).click()
  const resume = page.locator('.ws-restore')
  await expect(page.locator('.my-tactics')).toBeVisible()
  await expect.poll(() => resume.evaluate(b => b.getBoundingClientRect().bottom <=
    document.querySelector('.my-tactics')!.getBoundingClientRect().top)).toBe(true)
  await resume.tap()
  await expect(page.locator('.ws-shop')).toBeVisible()
  expect(sent).toHaveLength(0)
})

test('单骑战报按武将名显示，座次筛选和公开牌点数在侧栏与战报一致',async ({page}) => {
  await page.setViewportSize({width:1440,height:920})
  const view = market()
  resume(view)
  view.game!.players[0].generalName = '关羽'
  view.game!.players[1].generalName = '张飞'
  view.game!.wushuang!.roundNumber = 2
  view.messages = ['对局开始']
  view.cues = [
    {kind:'DuelNotice',sequence:1,sourceSeat:0,actorName:'关羽',targetSeats:[],label:'购买技能【制衡】',nature:'Normal',revision:1},
    {kind:'Draw',sequence:2,sourceSeat:1,actorName:'张飞',targetSeats:[],label:'摸牌',drawCount:2,nature:'Normal',revision:2},
    {kind:'Card',sequence:3,sourceSeat:0,actorName:'关羽',targetSeats:[1],label:'杀',nature:'Normal',revision:3,
      publicCard:card(9,'Slash','Heart')},
  ]
  const sent = await connect(page,view)
  const record = page.locator('.live-record')
  const row = record.locator('.record-lines p')
  const button = (name:string) => record.getByRole('button',{name,exact:true})
  await expect(page.locator('.ws-pile')).toContainText('第 2 轮')
  await expect(record.locator('nav button')).toHaveText(['全','一','二'])
  await expect(row).toHaveCount(3)
  await button('仅看 2 号位').click()
  await expect(row).toHaveText(['张飞 摸牌 × 2','关羽（你） 对 张飞 使用【杀】 ♥9'])
  await button('房间').click()
  await expect(record).toContainText('对局开始')
  await button('收起牌局记录').click()
  await expect(record.locator('.ws-room')).toBeHidden()
  await button('展开牌局记录').click()
  await button('牌局').click()
  await expect(row).toHaveCount(2)
  await button('仅看 1 号位').click()
  await expect(row.first()).toContainText('购买技能【制衡】')
  await button('全').click()
  await expect(row).toHaveCount(3)
  await page.keyboard.press('l')
  await page.getByLabel('搜索战报').fill('♥9')
  await expect(page.locator('.journal .log p')).toHaveCount(1)
  await expect(page.locator('.journal .log p')).toContainText('关羽（你） 对 张飞 使用【杀】 ♥9')
  expect(sent).toHaveLength(0)
})

test('同名武将只标注当前玩家为你，查看房间后保留翻阅位置，系统事件单独可查',async ({page}) => {
  await page.setViewportSize({width:1366,height:768})
  const view = market()
  resume(view)
  for (const player of view.game!.players) Object.assign(player,{generalName:'关羽',isHuman:true})
  view.cues = Array.from({length:44},(_,i) => ({
    kind:'Card',sequence:i+1,sourceSeat:0,actorName:'关羽',targetSeats:[1],label:'杀',nature:'Normal',revision:i+1,
  }))
  view.cues.push({kind:'Stage',sequence:45,sourceSeat:-1,actorName:'',targetSeats:[],label:'战局开始',nature:'Normal',revision:45})
  const sent = await connect(page,view)
  const list = page.locator('.record-lines')
  await expect(list.locator('p').first()).toHaveText('关羽（1）（你） 对 关羽（2） 使用【杀】')
  await list.evaluate(e => {e.scrollTop = 80})
  await expect.poll(() => list.evaluate(e => e.scrollTop)).toBe(80)
  await page.getByRole('button',{name:'房间',exact:true}).click()
  await page.getByRole('button',{name:'牌局',exact:true}).click()
  await expect.poll(() => list.evaluate(e => e.scrollTop)).toBe(80)
  await page.keyboard.press('l')
  await page.getByLabel('战报席位').selectOption({label:'系统事件'})
  await expect(page.locator('.journal .log p')).toHaveCount(1)
  await expect(page.locator('.journal .log p')).toContainText('战局开始')
  expect(sent).toHaveLength(0)
})

test('单骑初始奖励只有三项，展开说明、取消查看不会提交，选择只发送对应动作',async ({page}) => {
  const view = market()
  const offers = [product(0,'虎符Ⅱ',{tacticId:2288}),product(1,'愈战愈勇',{tacticId:2150}),product(2,'布阵',{tacticId:2153})]
  Object.assign(view.game!.wushuang!,{phase:'OpeningTactic',offers})
  view.actions = offers.map((item,n) => buy('choose-' + n,item))
  const sent = await connect(page,view)
  const window = page.getByRole('region',{name:'开局战法'})
  await expect(window.getByRole('button')).toHaveCount(3)
  await expect(window.locator('.combat-clock')).toContainText('请选择一项初始奖励')
  await window.getByLabel('查看战法 愈战愈勇').click()
  await expect(window.locator('.ws-reading:visible')).toContainText('愈战愈勇说明')
  await page.keyboard.press('Escape')
  await expect(window.locator('.ws-reading:visible')).toHaveCount(0)
  expect(sent).toHaveLength(0)
  await window.getByRole('button',{name:'选取战法 愈战愈勇'}).click()
  await expect(window).toHaveCount(0)
  expect(sent).toMatchObject([{actionId:'choose-1',promptId:11,expectedRevision:15,cardIds:[],targetSeats:[]}])
})

test('预览仅能查看和返回牌桌，牌面花色点数取自商品，旧快照无点数时留空',async ({page}) => {
  const view = market()
  resume(view)
  view.game!.wushuang!.offers.push(product(4,'闪',{kind:'Card',cardKind:'Dodge'}))
  const sent = await connect(page,view)
  const preview = page.getByRole('region',{name:'商店预览'})
  for (const exit of ['.ws-exit .ws-fold','.ws-exit']) {
    await page.getByRole('button',{name:'商店预览'}).click()
    await expect(preview.getByRole('button')).toHaveCount(1)
    await expect(preview.locator('.ws-cost > span')).toHaveCount(5)
    await expect(preview.locator('.rank')).toHaveCount(2)
    expect(await preview.locator('.rank img').evaluateAll(images => images.map(i => i.getAttribute('src'))))
      .toEqual(['/art/Cards/rank-black_A.png','/art/Cards/suit-club.png','/art/Cards/rank-red_J.png','/art/Cards/suit-diamond.png'])
    await expect(preview.locator('.ws-receive')).toHaveText(['获得卡牌','立即装备离开装备区后销毁','获得卡牌'])
    await expect(preview.getByLabel('查看装备 诸葛连弩').getByText('离开装备区后销毁')).toBeVisible()
    await preview.getByLabel('查看技能 制衡').click()
    await expect(preview.locator('.ws-reading:visible')).toContainText('制衡说明')
    await preview.locator(exit).click()
    await expect(preview).toHaveCount(0)
    await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  }
  expect(sent).toHaveLength(0)
})

test('单骑购买在原位盖章，收起可返回，锁定、免费刷新、付费刷新与结束使用服务端动作',async ({page}) => {
  const view = market()
  const shop = view.game!.wushuang!
  shop.freeRerolls = 1
  const sent = await connect(page,view,id => {
    if (id === 'gain') {
      shop.offers = shop.offers.filter(o => o.id !== tactic.id)
      shop.purchasedOffers = [tactic]
      shop.tokens--
    } else if (id === 'lock') shop.isLocked = !shop.isLocked
    else if (id === 'roll') {
      shop.purchasedOffers = []
      if (shop.freeRerolls) shop.freeRerolls--
      else shop.tokens--
    } else resume(view)
  })
  const window = page.getByRole('region',{name:'单骑商店'})
  const press = (name:string) => window.getByRole('button',{name}).click()
  await press('收起商店')
  await expect(window).toBeHidden()
  await page.getByRole('button',{name:'返回商店'}).click()
  await expect(window).toBeVisible()
  expect(sent).toHaveLength(0)
  await press('购买 眼线')
  const sold = window.getByRole('article').nth(2)
  await expect(sold).toHaveAccessibleName('眼线')
  await expect(sold.getByAltText('已购买')).toBeVisible()
  await expect(sold.getByRole('button')).toHaveCount(0)
  await press('锁定本页')
  await expect(window.getByRole('button',{name:'解锁本页'})).toHaveAttribute('aria-pressed','true')
  await press('免费刷新')
  await expect(window.getByAltText('已购买')).toHaveCount(0)
  await press('刷新 · 1 虎符')
  await expect(window.getByLabel('2 虎符',{exact:true})).toBeVisible()
  await press('继续战斗')
  await expect(window).toHaveCount(0)
  expect(sent.map(i => i.actionId)).toEqual(['gain','lock','roll','roll','end'])
  expect(sent.map(i => i.expectedRevision)).toEqual([15,16,17,18,19])
})

test('余额不足显示红价，满槽必须明确选择并确认替换，仅展示本席可用的替换对象',async ({page}) => {
  const view = market()
  const shop = view.game!.wushuang!
  shop.extraSkillIds = ['rende','paoxiao']
  shop.offers.push(product(4,'体魄Ⅲ',{tacticId:2263,cost:5}))
  view.actions = [buy('trade-a',skill,'paoxiao'),buy('trade-b',skill,'rende')]
  const sent = await connect(page,view)
  const window = page.getByRole('region',{name:'单骑商店'})
  const expensive = window.getByRole('button',{name:/体魄Ⅲ.*虎符不足/})
  await expect(expensive).toBeDisabled()
  await expect(expensive).toHaveCSS('color','rgb(255, 99, 99)')
  await expect(window.getByAltText('已满替换')).toBeVisible()
  await expect(window.getByRole('button',{name:'购买 眼线'})).toBeDisabled()
  const trade = window.getByRole('button',{name:'替换技能 制衡'})
  await trade.click()
  const dialog = page.getByRole('dialog',{name:'选择替换技能'})
  await expect(dialog.getByRole('button',{name:'武圣'})).toHaveCount(0)
  await expect(dialog.getByRole('button',{name:'确认替换'})).toBeDisabled()
  await dialog.getByRole('button',{name:'咆哮'}).click()
  await dialog.getByRole('button',{name:'取消'}).click()
  expect(sent).toHaveLength(0)
  await trade.click()
  await dialog.getByRole('button',{name:'仁德'}).click()
  await expect(dialog).toContainText('【仁德】 → 【制衡】')
  await dialog.getByRole('button',{name:'确认替换'}).click()
  await expect(window).toHaveCount(0)
  expect(sent.map(i => i.actionId)).toEqual(['trade-b'])
})

test('未满槽可直接买入，也可主动替换允许替换的武将初始技能',async ({page}) => {
  const view = market()
  view.game!.wushuang!.replaceableOriginalSkillIds = ['wusheng']
  view.actions.push(buy('swap-original',skill,'wusheng'))
  const sent = await connect(page,view)
  const window = page.getByRole('region',{name:'单骑商店'})
  await expect(window.getByRole('button',{name:'购买 制衡'})).toBeEnabled()
  await window.getByRole('button',{name:'改为替换技能 制衡'}).click()
  const dialog = page.getByRole('dialog',{name:'选择替换技能'})
  await dialog.getByRole('button',{name:'武圣'}).click()
  await dialog.getByRole('button',{name:'确认替换'}).click()
  await expect(window).toHaveCount(0)
  expect(sent.map(i => i.actionId)).toEqual(['swap-original'])
})

test.use({hasTouch:true})

test('短屏和竖屏上保留价格、结算与刷新入口，触摸商品查看说明不误购',async ({page}) => {
  const view = market()
  const sent = await connect(page,view)
  const shelf = page.locator('.ws-stock')
  await expect(shelf).toBeVisible()
  for (const [width,height] of [[1990,1247],[1024,768],[812,375],[480,320],[390,844],[320,568]]) {
    await page.setViewportSize({width,height})
    await expect.poll(() => shelf.evaluate(e => e.scrollWidth <= e.clientWidth && e.scrollHeight <= e.clientHeight)).toBe(true)
    for (const selector of ['.ws-exit','.ws-roll','.ws-lock','.ws-fold','.ws-cost > button']) {
      const visible = await page.locator(selector).evaluateAll(els => els.every(el => {
        const b = el.getBoundingClientRect()
        return el.contains(document.elementFromPoint(b.x + b.width / 2,b.y + b.height / 2))
      }))
      expect(visible, width + 'x' + height + ' ' + selector).toBe(true)
    }
  }
  await shelf.getByLabel('查看战法 眼线').tap()
  await expect(shelf.locator('.ws-reading:visible')).toContainText('眼线说明')
  expect(sent).toHaveLength(0)
})
