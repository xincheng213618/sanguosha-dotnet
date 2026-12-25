import { expect, test, type Page } from '@playwright/test'
import { action, card, room } from './fixtures'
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
  await expect(page.locator('.player-tactics img')).toHaveAttribute('src','/art/Shanhe/2148.png')
  await expect(page.getByRole('dialog')).not.toContainText('我方战法说明')
  await expect(page.locator('.skill-group')).not.toContainText('战法效果')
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
  await expect(page.locator('.skill-group')).toHaveText(/武圣/)
  await expect(page.locator('.skill-group')).not.toContainText('应急方案')
})

function manyTactics() {
  const view = duel()
  const ids = [2008,2132,2227,2167,2122,2164,2133,2103,2076,2150,2307,2196]
  view.wushuangTactics = ids.map((id,i) => ({id, name:'战法' + (i + 1), description:'效果' + (i + 1), quality:i % 4 + 1}))
  view.game!.wushuang!.tacticIds = ids
  view.game!.players[0].wushuangTacticIds = ids
  view.game!.players[1].wushuangTacticIds = ids.slice(0,10)
  return view
}

test('单骑双方战法在桌面完整排开，窄屏逐组查看，不占用手牌', async ({page}) => {
  const view = manyTactics()
  await page.setViewportSize({width:1958,height:1247})
  await connect(page,view)
  const mine = page.getByRole('group',{name:'我的战法'})
  const enemy = page.getByRole('group',{name:'对手战法'})
  await expect(mine.locator('[data-tactic]')).toHaveCount(12)
  await expect(enemy.locator('[data-tactic]')).toHaveCount(10)
  await expect(page.locator('.duel-pages')).toHaveCount(0)
  for (const [width,height] of [[1958,1247],[812,375],[480,320],[390,844],[320,568]]) {
    await page.setViewportSize({width,height})
    for (const group of [mine,enemy]) {
      await expect.poll(() => group.evaluate(box => {
        const area = box.getBoundingClientRect()
        return [...box.querySelectorAll('button')].every(el => {
          const r = el.getBoundingClientRect()
          return r.left >= area.left - 1 && r.right <= area.right + 1 && r.top >= area.top - 1 &&
            r.bottom <= area.bottom + 1 && el.contains(document.elementFromPoint(r.x + r.width/2,r.y + r.height/2))
        })
      })).toBe(true)
    }
  }
  for (const group of [mine,enemy]) {
    const next = group.getByRole('button',{name:'下一组战法'})
    const seen = []
    for (let i = 0; i < 12; ++i) {
      seen.push(...await group.locator('[data-tactic]').evaluateAll(items => items.map(item => Number(item.getAttribute('data-tactic')))))
      if (await next.isDisabled()) break
      await next.tap()
    }
    expect(seen).toEqual(view.game!.players[group === mine ? 0 : 1].wushuangTacticIds)
    await group.getByRole('button',{name:'上一组战法'}).tap()
  }
  await expect(page.getByRole('dialog')).toHaveCount(0)
})

test('收起牌局记录后，多排战法和翻页按钮仍然避开出牌区',async ({page}) => {
  const view = manyTactics()
  view.game!.players[0].wushuangTacticIds!.push(2121)
  view.wushuangTactics!.push({id:2121,name:'应急预案',description:'效果',quality:1})
  await connect(page,view)
  for (const [width,height] of [[1440,900],[1031,652],[1958,1247]]) {
    await page.setViewportSize({width,height})
    for (const toggle of ['收起牌局记录','展开牌局记录']) {
      await expect(page.locator('.my-tactics .duel-pages')).toBeVisible()
      await expect.poll(() => page.locator('.decision .actions').evaluate(box => {
        const actions = [...box.querySelectorAll('button')].map(b => b.getBoundingClientRect())
        return actions.length > 0 && [...document.querySelectorAll('.my-tactics button')].every(b => {
          const r = b.getBoundingClientRect()
          return actions.every(a => r.left >= a.right || r.right <= a.left || r.top >= a.bottom || r.bottom <= a.top)
        })
      })).toBe(true)
      await page.getByRole('button',{name:toggle}).click()
    }
  }
})

test('单骑窄屏自动显示可用战法，点击前不代替玩家发动',async ({page}) => {
  const view = manyTactics()
  const skillId = 'wushuang:tactic-2196'
  view.game!.players[0].skills = [{id:skillId, name:'战法12', description:'效果12'}]
  view.actions.unshift(action('activate','UseProgramSkill',[],[],{skillId}))
  const sent:string[] = []
  await page.route('**/api/rooms/891243/input', r => {
    sent.push(r.request().postDataJSON().actionId)
    return r.fulfill({json:{accepted:true,view}})
  })
  await page.setViewportSize({width:390,height:844})
  await connect(page,view)
  const button = page.getByRole('button',{name:'发动战法 战法12'})
  await expect(button).toBeVisible()
  expect(sent).toHaveLength(0)
  await button.tap()
  await expect.poll(() => sent).toEqual(['activate'])
})

test('单骑默认四格装备，装备宝物后显示，密集手牌选中后完整浮出',async ({page}) => {
  const view = duel()
  const me = view.game!.players[0]
  me.equipment = []
  me.hand = Array.from({length:28},(_,i)=>card(i + 1,'Slash'))
  me.handCount = me.hand.length
  view.actions.unshift(action('play','Slash',[16],[1]))
  await connect(page,view)
  await expect(page.locator('.gear-slot')).toHaveCount(4)
  const picked = page.locator('.hand-card[data-card-id="16"]')
  await picked.tap()
  await expect(picked).toHaveAttribute('aria-pressed','true')
  for (const [width,height] of [[1440,900],[390,844]]) {
    await page.setViewportSize({width,height})
    await expect.poll(() => picked.evaluate(el => {
      const area = el.closest('.hand-window')!.getBoundingClientRect()
      const face = el.querySelector('.card-face')!.getBoundingClientRect()
      return face.left >= area.left - 1 && face.right <= area.right + 1 && face.width <= el.getBoundingClientRect().width + 1
    })).toBe(true)
  }
  me.equipment.push({...card(87,'WoodenOx'),displayName:'木牛流马',occupiedEquipmentSlot:'Treasure'})
  await page.reload()
  await expect(page.locator('.gear-slot')).toHaveCount(5)
  await expect(page.locator('[data-equipment-id="87"]')).toBeVisible()
})

async function pickFirstTactic(page:Page,effects:boolean,motion:boolean,shop?: 'immediate' | 'after-plays' | 'after-hit' | 'expiring') {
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
    next.game!.players[1].isHuman = false
    if (shop) {
      Object.assign(next.game!.wushuang!,{phase:'Shopping',canShop:true,windowId:2,offers:window.offers})
      next.game!.pendingDecision!.kind = 'ProgramTrigger'
      next.actions = [action('buy','BuyWushuangOffer',[],[],{offerId:'first'}),action('finish','FinishWushuangShop')]
      next.shopRemainingMilliseconds = shop === 'expiring' ? 1800 : 20000
      if (shop === 'after-hit') {
        next.game!.players[0].hp = 2
        next.cues = [
          {sequence:1, revision:16, kind:'Damage', sourceSeat:1, targetSeats:[0], actorName:'张飞',
            label:'−1', nature:'Normal', hpDelta:-1, remainingHp:2},
          {sequence:2, revision:16, kind:'Skill', sourceSeat:1, targetSeats:[], actorName:'张飞',
            label:'直言', nature:'Normal', skillId:'zhiyan'},
        ]
      } else if (shop !== 'immediate') next.cues = Array.from({length:6},(_,i) => ({
        sequence:i+1, revision:16, kind:'Card', cardKind:'Slash', label:'杀', sourceSeat:1,
        targetSeats:[0], actorName:'张飞', nature:'Normal',
      }))
    }
    next.game!.pendingDecision!.revision = ++next.game!.revision
    next.game!.pendingDecision!.promptId.value++
    Object.assign(view,next)
    await r.fulfill({json:{accepted:true,view}})
  })
  await page.addInitScript(enabled=>localStorage.setItem('card.profile',JSON.stringify({effects:enabled,sounds:false})),effects)
  await connect(page,view,motion)
  await page.getByRole('button',{name:'选取战法'}).click()
}

test('开战只在首次选取完战法后出现，不阻挡出牌或在刷新时重播',async ({page})=>{
  await pickFirstTactic(page,true,true)
  const opening = page.locator('.duel-opening')
  await expect(opening).toHaveCSS('pointer-events','none')
  await expect.poll(() => opening.locator('.duel-gold,.duel-emblem').evaluateAll(images =>
    new Set((images as HTMLImageElement[]).filter(im => im.complete && im.naturalWidth > 0).map(im => im.currentSrc)).size
  )).toBe(2)
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  await expect(opening).toHaveCount(0)
  await page.reload()
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  await expect(opening).toHaveCount(0)
})

test('AI 首回合没有请求响应时，开战标记仍出现且不遮住限时商店',async ({page}) => {
  await pickFirstTactic(page,true,true,'immediate')
  const badge = page.locator('.duel-opening[data-market]')
  await expect(badge).toBeVisible()
  expect(await badge.evaluate(b => b.getBoundingClientRect().bottom <
    document.querySelector('.market-offer')!.getBoundingClientRect().top)).toBeTruthy()
  await expect(page.getByRole('button',{name:'继续战斗'})).toBeEnabled()
  await expect(badge).toHaveCount(0)
  await page.reload()
  await expect(page.getByRole('button',{name:'继续战斗'})).toBeVisible()
  await expect(badge).toHaveCount(0)
})

for (const entry of ['进入商店','Esc','播完']) {
  test('单骑首回合 AI 连续出牌后可通过' + entry + '打开商店', async ({page}) => {
    await pickFirstTactic(page,entry !== 'Esc',true,'after-plays')
    const shortcut = page.getByRole('button',{name:'进入商店'})
    const shop = page.getByRole('button',{name:'继续战斗'})
    await expect(shortcut).toBeVisible()
    await expect(shop).toBeHidden()
    if (entry === '进入商店') await shortcut.click()
    if (entry === 'Esc') await page.keyboard.press('Escape')
    await expect(shop).toBeVisible({timeout:entry === '播完' ? 5000 : 1000})
    await expect(shop).toBeEnabled()
    await expect(shortcut).toBeHidden()
  })
}

test('单骑放弃响应后先看到扣血，再打开商店，关闭动画也保留结果', async ({page}) => {
  await pickFirstTactic(page,false,true,'after-hit')
  await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','2')
  const shop = page.getByRole('button',{name:'继续战斗'})
  await expect(shop).toBeHidden()
  await expect(page.getByRole('button',{name:'进入商店'})).toBeVisible()
  await expect(shop).toBeVisible()
})

test('单骑商店即将结束时直接开放购买', async ({page}) => {
  await pickFirstTactic(page,true,true,'expiring')
  await expect(page.getByRole('button',{name:'继续战斗'})).toBeVisible({timeout:1000})
  await expect(page.getByRole('button',{name:'进入商店'})).toBeHidden()
})

for (const effects of [true,false]) {
  test((effects ? '系统减少动态效果' : '关闭战斗特效') + '时选完战法直接操作',async ({page})=>{
    await pickFirstTactic(page,effects,!effects)
    await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
    await expect(page.locator('.duel-opening')).toHaveCount(0)
  })
}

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
