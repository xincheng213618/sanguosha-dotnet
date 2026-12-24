import { expect, test, type Page } from '@playwright/test'
import { action, room } from './fixtures'
import type { RoomView } from '../src/game/protocol'

function duel() {
  const view = room([action('end', 'EndPlay')])
  Object.assign(view.room, {id:'891243', modeId:'wushuang:solo', modeName:'单骑无双', capacity:2, ai:0})
  view.wushuangTactics = [
    {id:2121, name:'应急方案', description:'我方战法说明', quality:3},
    {id:2148, name:'血战Ⅱ', description:'对手战法说明', quality:2},
  ]
  const game = view.game!
  game.wushuang = {
    seat:0, level:1, experience:0, experienceToNextLevel:2, tokens:1,
    extraSkillIds:['my-skill'], tacticIds:[2121], offers:[], purchasedOffers:[], canShop:false,
    rerollCost:1, levelUpCost:1, remainingMilliseconds:0, revision:2, firstNormalSeat:0,
    extraSkillCapacity:2, freeRerolls:0, replaceableOriginalSkillIds:[], phase:'Closed', windowId:1, isLocked:false,
  }
  game.players[0].wushuangTacticIds = [2121]
  game.players[1] = {...game.players[1], generalName:'张飞', wushuangTacticIds:[2148],
    wushuangExtraSkillIds:['extra'], wushuangFreeSkillSlots:2, skills:[
      {id:'one', name:'替身', description:'第一项说明'},
      {id:'two', name:'咆哮', description:'第二项说明', tags:'Locked'},
      {id:'extra', name:'飞扬', description:'额外技能说明'},
      {id:'wushuang:tactic-2148', name:'血战Ⅱ', description:'战法效果'},
    ]}
  return view
}

async function connect(page: Page, view: RoomView, animation=false) {
  await page.emulateMedia({reducedMotion:animation ? 'no-preference' : 'reduce'})
  await page.addInitScript(roomId => sessionStorage.setItem('card.seat', JSON.stringify({
    roomId, seat:0, token:'b'.repeat(64),
  })), view.room.id)
  await page.route('**/api/rooms/' + view.room.id, route => route.fulfill({json:view}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.goto('/')
  await expect(page.locator(view.game?.wushuang?.canShop ? '.battle-market' : '.station .fighter')).toBeVisible()
  return page.getByRole('region', {name:'对手技能和战法'})
}

test.use({hasTouch:true})

test('单骑对手区分武将技、已购技能和己方战法，可触摸查看公开说明', async ({page}) => {
  const panel = await connect(page, duel())
  await expect(panel.locator('.duel-skill-row').first().locator('button')).toHaveText(['替身','咆哮'])
  await expect(panel.getByRole('group', {name:'额外技能'}).locator('.duel-skill')).toHaveText(['空','空','飞扬'])
  await expect(panel.getByRole('button', {name:'查看锁定技 咆哮'})).toHaveCount(1)
  await expect(panel.locator('button')).toHaveText(['替身','咆哮','飞扬','血战Ⅱ'])
  await expect(panel.locator('img')).toHaveAttribute('src', '/art/Shanhe/2148.png')
  await expect.poll(() => panel.locator('img').evaluate(img => (img as HTMLImageElement).naturalWidth)).toBeGreaterThan(0)
  for (const [width,height] of [[2010,1206],[812,375],[480,320],[390,844],[320,568]]) {
    await page.setViewportSize({width,height})
    const bounds = (await panel.boundingBox())!
    const fighter = (await page.locator('.station .fighter').boundingBox())!
    expect(bounds.x).toBeGreaterThanOrEqual(0)
    expect(bounds.x + bounds.width).toBeLessThan(fighter.x)
    expect(bounds.y + bounds.height).toBeLessThanOrEqual(fighter.y + fighter.height + 1)
    expect(await panel.evaluate(p => p.scrollHeight <= p.clientHeight && p.scrollWidth <= p.clientWidth)).toBe(true)
  }
  await panel.getByRole('button', {name:'查看战法 血战Ⅱ'}).tap()
  await expect(page.getByRole('dialog')).toContainText('对手战法说明')
  await page.keyboard.press('Escape')
  await panel.getByRole('button', {name:'查看技能 飞扬'}).tap()
  await expect(page.getByRole('dialog')).toContainText('额外技能说明')
})

test('自己的战法使用独立图标，不占用普通技能栏',async ({page})=>{
  const view = duel()
  view.game!.players[0].skills = [
    {id:'wushuang:tactic-2121',name:'应急方案',description:'我方战法说明'},
    {id:'classic:wusheng',name:'武圣',description:'红牌可当杀使用'},
  ]
  await connect(page,view)
  const self = page.locator('.my-stats')
  await expect(self.locator('.skill-button')).toHaveText(['武圣'])
  const mark = self.getByRole('button',{name:'查看战法 应急方案'})
  await expect(mark.locator('img')).toHaveAttribute('src','/art/Shanhe/2121.png')
  await mark.tap()
  await expect(page.getByRole('dialog')).toContainText('我方战法说明')
})

test('开战只在首次选取完战法后出现，不阻挡出牌或在刷新时重播',async ({page})=>{
  const view = duel()
  view.game!.turnNumber = 0
  const window = view.game!.wushuang!
  window.phase = 'OpeningTactic'
  window.canShop = true
  window.offers = [{id:'first',name:'应急方案',cost:0,kind:'Tactic',quality:3,requiredLevel:1,skillId:null,
    tacticId:2121,cardKind:null,description:'我方战法说明'}]
  view.game!.pendingDecision!.kind = 'ProgramTrigger'
  view.actions = [action('open','BuyWushuangOffer',[],[],{offerId:'first'})]
  await page.route('**/api/rooms/891243/input', async r=>{
    const next = duel()
    next.version++
    next.game!.turnNumber = 1
    next.game!.pendingDecision!.revision = ++next.game!.revision
    next.game!.pendingDecision!.promptId.value++
    Object.assign(view,next)
    await r.fulfill({json:{accepted:true,view}})
  })
  await page.addInitScript(()=>localStorage.setItem('card.profile',JSON.stringify({effects:true,sounds:false})))
  await connect(page,view,true)
  await page.getByRole('button',{name:'选取战法'}).click()
  const opening = page.locator('.duel-opening')
  await expect(opening).toHaveCSS('pointer-events','none')
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  await expect(opening).toHaveCount(0)
  await page.reload()
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  await expect(opening).toHaveCount(0)
})

test('旧快照无公开槽位时不推测空位或套用本人的选购结果', async ({page}) => {
  const view = duel()
  const opponent = view.game!.players[1]
  delete opponent.wushuangFreeSkillSlots
  delete opponent.wushuangExtraSkillIds
  opponent.wushuangTacticIds = []
  const panel = await connect(page, view)
  await expect(panel.locator('button')).toHaveText(['替身','咆哮','飞扬'])
  await expect(panel.getByRole('group', {name:'额外技能'})).toHaveCount(0)
  await expect(panel.locator('img')).toHaveCount(0)
})

for (const reason of ['武将未公开','身份隐匿','普通模式']) {
  test(reason + '时不显示单骑对手区', async ({page}) => {
    const view = duel()
    if (reason === '武将未公开') view.game!.players[1].isGeneralPublic = false
    if (reason === '身份隐匿') view.game!.players[1].identityConcealed = true
    if (reason === '普通模式') {
      view.room.modeId = 'identity:lan-5'
      delete view.game!.wushuang
    }
    await expect(await connect(page, view)).toHaveCount(0)
  })
}
