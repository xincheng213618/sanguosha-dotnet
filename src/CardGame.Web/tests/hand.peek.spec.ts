import { expect, test, type Page } from '@playwright/test'
import { action, card, player, room } from './fixtures'
import type { RoomView } from '../src/game/protocol'

test('演武场五谷领取之后才能查看梅花七杀，回退时重建手牌与次数', async ({page}) => {
  await page.setViewportSize({width:1680,height:1000})
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.goto('/#practice/harvest')
  const actor = page.locator('.station [data-fx-seat="2"]')
  const counter = actor.locator('.hand-peek-trigger')
  const panel = page.getByRole('dialog',{name:'貂蝉的手牌'})
  const position = page.getByRole('slider',{name:'演出进度'})
  await position.fill('100')
  await expect(counter).toHaveText('15/3')
  await expect(actor.locator('.slash-quota')).toContainText('0 / 1')
  await counter.click()
  await expect(panel.locator('.sealed-card')).toHaveCount(14)
  await expect(panel.locator('.hand-peek-stack')).toHaveText('14张其他牌')
  const face = panel.locator('.printed-card[data-kind=Slash]')
  await expect(face.locator('.rank img').first()).toHaveAttribute('src',/rank-black_7\.png$/)
  await expect(face.locator('.rank img').last()).toHaveAttribute('src',/suit-club\.png$/)
  const popup = (await panel.boundingBox())!
  const crown = (await page.locator('.station.crown').first().boundingBox())!
  expect(popup.y).toBeGreaterThan(crown.y + crown.height)
  await position.fill('0')
  await counter.click()
  await expect(panel.locator('.sealed-card')).toHaveCount(15)
  await expect(panel.locator('.printed-card')).toHaveCount(0)
})

async function table(page:Page, prepare?:(view:RoomView) => void) {
  const view = room([action('attack-1','Slash',[1],[1]),action('attack-4','Slash',[1],[4]),action('end','EndPlay')])
  view.room.id = '832441'
  view.game!.players = ['guan-yu','cao-cao','zhao-yun','zhou-yu','lu-bu'].map((id,i) => ({
    ...player(i), generalId:'classic:' + id, generalName:['关羽','曹操','赵云','周瑜','吕布'][i], portraitKey:id,
  }))
  prepare?.(view)
  const sent:string[] = []
  await page.addInitScript(roomId => sessionStorage.setItem('card.seat',JSON.stringify({
    roomId,token:'a'.repeat(64),seat:0,
  })),view.room.id)
  await page.route('**/api/rooms/832441', r => r.fulfill({json:view}))
  let push!: () => void
  await page.routeWebSocket('**/stream',ws => ws.onMessage(() => {
    push = () => ws.send(JSON.stringify(view))
    push()
  }))
  await page.route('**/api/rooms/832441/input',r => {
    sent.push(r.request().postDataJSON().actionId)
    return r.fulfill({json:{view,accepted:true,error:null}})
  })
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.goto('/')
  const face = (seat:number) => page.locator('[data-fx-seat="' + seat + '"] .face')
  const counter = (seat:number) => page.locator('[data-fx-seat="' + seat + '"] .hand-peek-trigger')
  const panel = page.locator('.hand-peek')
  await expect(counter(1)).toBeVisible()
  await expect.poll(() => !!push).toBe(true)
  return { sent, face, counter, panel, update: (change:(view:RoomView) => void) => {
    change(view)
    view.version++
    view.game!.pendingDecision!.revision = ++view.game!.revision
    push()
  } }
}

test('点别人的手牌数不选目标，关掉手牌仍可点头像出杀', async ({page}) => {
  const { sent, face, counter, panel } = await table(page)
  await expect(counter(0)).toHaveCount(0)
  const slash = page.locator('.hand-card[data-card-id="1"]')
  await slash.click()
  await counter(1).click()
  await expect(panel).toHaveAccessibleName('曹操的手牌')
  await expect(panel.locator('.sealed-card')).toHaveCount(4)
  await expect(panel.locator('.hand-peek-stack')).toHaveText('4张其他牌')
  await panel.locator('.sealed-card').first().click()
  await expect(face(1)).toHaveAttribute('aria-pressed','false')
  await page.keyboard.press('Escape')
  await expect(panel).toHaveCount(0)
  await expect(slash).toHaveAttribute('aria-pressed','true')
  await counter(4).press('Enter')
  await expect(panel).toHaveAccessibleName('吕布的手牌')
  await counter(1).click()
  await expect(panel).toHaveCount(1)
  await face(1).click()
  await expect(panel).toHaveCount(0)
  await expect(face(1)).toHaveAttribute('aria-pressed','true')
  expect(sent).toHaveLength(0)
  await page.getByRole('button',{name:'确定',exact:true}).click()
  await expect.poll(() => sent).toEqual(['attack-1'])
})

test('14 张暗牌叠放在左侧，公开牌不含实体编号，标题不带手牌上限', async ({page}) => {
  const { counter, panel } = await table(page,view => {
    view.game!.currentSeat = 1
    view.publicHands = {1:[{kind:'Slash',suit:'Club',rank:7,rankText:'7',displayName:'杀'}]}
    Object.assign(view.game!.players[1],{handCount:15,handLimit:3,
      hand:[{...card(41,'Peach','Heart'),displayName:'未公开的桃'}, {...card(42,'Dodge'),publicHandOwnerSeat:3}]})
  })
  await expect(counter(1)).toHaveText('15/3')
  await counter(1).click()
  await expect(panel.locator('.hand-peek-title')).toHaveText('曹操的手牌：15')
  await expect(panel.locator('.sealed-card')).toHaveCount(14)
  await expect(panel.locator('.hand-peek-stack')).toHaveText('14张其他牌')
  await expect(panel.locator('.printed-card')).toHaveCount(1)
  await expect(panel.locator('.printed-card')).toHaveAttribute('data-kind','Slash')
  await expect(panel.locator('.printed-card .rank img')).toHaveCount(2)
  expect(await panel.innerHTML()).not.toMatch(/未公开的桃|Peach|Dodge/)
  const back = (await panel.locator('.hand-peek-stack').boundingBox())!
  const front = (await panel.locator('.printed-card').boundingBox())!
  expect(back.width / front.width).toBeCloseTo(5.2,1)
  expect(back.x + back.width).toBeLessThanOrEqual(front.x)
  expect(front.x + front.width).toBeLessThan((await counter(1).boundingBox())!.x)
  await counter(1).click()
  await expect(panel).toHaveCount(0)
})

test('公开、获准查看、空手牌都按当前座位的授权显示', async ({page}) => {
  const { counter, panel } = await table(page,view => {
    const known = {...card(52,'Lightning','Heart'),publicHandOwnerSeat:2,rank:12,rankText:'Q',displayName:'闪电'}
    Object.assign(view.game!.players[2],{hand:[known]})
    Object.assign(view.game!.players[3],{hand:[card(50,'Slash'),card(51,'Dodge')],viewerCanUseHand:true,handCount:2})
    Object.assign(view.game!.players[4],{handCount:0})
  })
  await counter(2).click()
  await expect(panel.locator('.sealed-card')).toHaveCount(3)
  await expect(panel.locator('.printed-card')).toHaveCount(1)
  await expect(panel.locator('.printed-card')).toHaveAccessibleName('闪电')
  await counter(3).click()
  await expect(panel.locator('.printed-card')).toHaveCount(2)
  await expect(panel.locator('.hand-peek-stack')).toHaveCount(0)
  await counter(4).click()
  await expect(panel).toContainText('暂无手牌')
  await expect(panel.locator('.card-face')).toHaveCount(0)
})

test('AI 连续出牌时手牌上限跟随回合，打闪不会抢走出杀计数', async ({page}) => {
  await page.clock.install()
  const {counter,update} = await table(page,view => {
    for (const p of view.game!.players.slice(1)) p.isHuman = false
  })
  const quota = page.locator('.fighter .slash-quota')
  await page.clock.pauseAt(new Date((await page.evaluate(()=>Date.now())) + 500))
  update(view=>{
    const actor = {revision:16,sourceSeat:1,actorName:'曹操',targetSeats:[],nature:'Normal'}
    const next = {...actor,sourceSeat:2,actorName:'赵云'}
    view.cues = [
      {...actor,sequence:1,kind:'Turn',label:'回合开始',counters:{handCount:14,handLimit:3}},
      {...actor,sequence:2,kind:'Draw',label:'摸牌',drawCount:2},
      {...actor,sequence:3,kind:'Card',label:'杀',cardKind:'Slash',targetSeats:[2],
        counters:{handCount:15,handLimit:3,slashCount:4,slashLimit:1}},
      {...next,sequence:4,kind:'Response',label:'打出闪',cardKind:'Dodge'},
      {...next,sequence:5,kind:'Turn',label:'回合开始',counters:{handCount:4,handLimit:4}},
      {...next,sequence:6,kind:'Card',label:'酒',cardKind:'Alcohol',
        counters:{handCount:3,handLimit:4,slashCount:0,slashLimit:1}},
      {...next,sequence:7,kind:'Card',label:'杀',cardKind:'Slash',targetSeats:[1],
        counters:{handCount:2,handLimit:4,slashCount:1,slashLimit:1}},
    ]
  })
  await expect(page.locator('.decision')).toBeHidden()
  await page.clock.runFor(280)
  await expect(counter(1)).toHaveText('16/3')
  await expect(quota).toHaveCount(0)
  await page.clock.runFor(315)
  await expect(counter(1)).toHaveText('15/3')
  await expect(quota).toContainText('4 / 1')
  await page.clock.runFor(590)
  await expect(counter(1)).toHaveText('15/3')
  await expect(quota).toContainText('4 / 1')
  await page.clock.runFor(600)
  await expect(counter(1)).toHaveText('15')
  await expect(counter(2)).toHaveText('3/4')
  await expect(quota).toContainText('0 / 1')
  await page.clock.runFor(600)
  await expect(counter(2)).toHaveText('2/4')
  await expect(quota).toContainText('1 / 1')
  await page.clock.runFor(600)
  await expect(quota).toHaveCount(0)
})

test('撤销看牌权限后，卡牌演出期间也立即收回已展开的牌面', async ({page}) => {
  await page.clock.install()
  const {counter,panel,update} = await table(page,view => {
    Object.assign(view.game!.players[1],{viewerCanUseHand:true,hand:[card(50,'Peach')],handCount:1})
  })
  await counter(1).click()
  await expect(panel.locator('.printed-card')).toHaveCount(1)
  await page.clock.pauseAt(new Date((await page.evaluate(()=>Date.now())) + 500))
  update(view=>{
    Object.assign(view.game!.players[1],{hand:[],viewerCanUseHand:false})
    view.cues = [1,2,3].map(sequence=>({
      sequence, revision:16, kind:'Card', cardKind:'Slash', sourceSeat:2,
      targetSeats:[0], label:'杀', actorName:'赵云',nature:'Normal',
    }))
  })
  await expect(panel.locator('.sealed-card')).toHaveCount(1)
  await expect(panel.locator('.printed-card')).toHaveCount(0)
  await page.clock.fastForward(5000)
  await expect(panel.locator('.printed-card')).toHaveCount(0)
})

test('牌面只显示服务端实际公开的信息，撤回后不保留旧牌', async ({page}) => {
  const {counter,panel,update} = await table(page)
  await counter(1).click()
  update(view => { view.publicHands = {1:[{kind:'Slash',suit:'Club',displayName:'杀'}]} })
  await expect(panel.locator('.printed-card')).toHaveCount(1)
  await expect(panel.locator('.printed-card .rank img')).toHaveCount(1)
  await expect(panel.locator('.hand-peek-stack')).toHaveText('3张其他牌')
  update(view => { delete view.publicHands })
  await expect(panel.locator('.hand-peek-stack')).toHaveText('4张其他牌')
  await expect(panel.locator('.printed-card')).toHaveCount(0)
})

test('拖出杀后在手牌数字上松手，不锁定该武将', async ({page}) => {
  const {counter,panel,face,sent} = await table(page)
  const slash = page.locator('.hand-card[data-card-id="1"]')
  const source = (await slash.boundingBox())!
  const target = (await counter(1).boundingBox())!
  await page.mouse.move(source.x + 10,source.y + 20)
  await page.mouse.down()
  await page.mouse.move(target.x + target.width / 2,target.y + target.height / 2,{steps:9})
  await expect(page.locator('.aim-guide')).toBeVisible()
  await expect(page.locator('.aim-guide')).not.toHaveClass(/locked/)
  await page.mouse.up()
  await expect(panel).toHaveCount(0)
  await expect(face(1)).not.toHaveAttribute('aria-pressed','true')
  expect(sent).toHaveLength(0)
})

test('窄屏大量手牌能在浮层内左右滚动，不撑开牌桌', async ({page}) => {
  await page.setViewportSize({width:360,height:740})
  const {counter,panel} = await table(page,view => {
    view.game!.players[1].handCount = 26
    view.publicHands = {1:Array.from({length:12},()=>({kind:'Slash',suit:'Club',displayName:'杀'}))}
  })
  await counter(1).click()
  await expect(panel).toBeVisible()
  for (const size of [{width:360,height:740},{width:740,height:360}]) {
    await page.setViewportSize(size)
    const row = panel.locator('.hand-peek-row')
    await expect.poll(async () => {
      const box = (await panel.boundingBox())!
      return box.x > 0 && box.y > 0 && box.x + box.width < size.width && box.y + box.height < size.height
    }).toBe(true)
    await expect(panel.locator('.printed-card').first()).toBeInViewport({ratio:.98})
    await row.hover()
    await page.mouse.wheel(0,1300)
    await expect(panel.locator('.printed-card').last()).toBeInViewport({ratio:.98})
    await row.evaluate(el => { el.scrollLeft = 0 })
  }
})
