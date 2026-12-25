import { expect, test, type Page } from '@playwright/test'
import { action, card, player, room } from './fixtures'
import type { PromptChoice, RoomInput, RoomView, ShanheTactic } from '../src/game/protocol'

const armor = {id:'tactic-build-2072', skillId:'shanhe:current-tiebushan-2072', name:'铁布衫Ⅱ',
  description:'每场战斗开局，你获得2点护甲。', rarity:2, icon:'/art/Shanhe/2072.png'}
const counter = {id:'tactic-fanci', skillId:'shanhe:fanci', name:'反刺',
  description:'首次受到伤害后，对所有敌人各造成1点伤害。', rarity:2, icon:'/art/Shanhe/2317.png'}
const converted = {id:'conversion', skillId:'conversion:attack', name:'转化',
  description:'按本次行动指定的牌转化为杀。', rarity:3}

function give(view:RoomView, tactics:ShanheTactic[]) {
  const me = view.game!.players[0]
  me.shanheTactics = tactics
  me.skills = [
    {id:'one',name:'烈计',description:'武将技一'},
    {id:'two',name:'趋舟',description:'武将技二'},
    ...tactics.flatMap(t => t.skillId ? [{id:t.skillId,name:t.name,description:t.description}] : []),
  ]
  view.skillProgress = [{contentId:'two',progressText:'1/1',stateText:'',description:'武将技二'}]
  return view
}

async function table(page:Page,view:RoomView) {
  const sent:RoomInput[] = []
  const roomId = view.room.id = '941375'
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(id => sessionStorage.setItem('card.seat', JSON.stringify({
    roomId:id,seat:0,token:'b'.repeat(64),
  })), roomId)
  await page.route('**/api/rooms/' + roomId, r => r.fulfill({json:view}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route('**/api/rooms/' + roomId + '/input', async r => {
    sent.push(r.request().postDataJSON())
    await r.fulfill({json:{accepted:true,view:{...view,version:view.version + 1}}})
  })
  await page.goto('/')
  await expect(page.getByRole('group', {name:'我的战法'})).toBeVisible()
  return sent
}

test.use({hasTouch:true})

test('战法分列在手牌上方，武将技保留在头像旁，进度只显示在资料中',async ({page}) => {
  const view = give(room([action('end','EndPlay')]), [armor,counter])
  const sent = await table(page,view)
  const icons = page.getByRole('group',{name:'我的战法'})
  await expect(icons.locator('.tactic-name')).toHaveText(['铁布衫Ⅱ','反刺'])
  await expect(icons.locator('button')).toHaveCount(2)
  await expect.poll(() => icons.locator('img').evaluateAll(images =>
    images.filter(i => (i as HTMLImageElement).naturalWidth > 0).length)).toBe(2)
  await expect(page.locator('.skill-button')).toHaveText(['烈计','趋舟'])
  await expect(page.locator('.gear-slot')).toHaveCount(4)
  await expect(page.locator('.dock')).not.toContainText('1/1')
  await icons.getByRole('button',{name:'查看战法 反刺'}).tap()
  const details = page.getByRole('dialog')
  await expect(details).toContainText('1/1')
  await expect(details.getByText('铁布衫Ⅱ',{exact:true})).toHaveCount(1)
  expect(sent).toHaveLength(0)
})

test('长战法名保留等级，原创徽标也能在资料内查阅', async ({page}) => {
  const list = [
    ['tactic-economy-2024', '日行千里Ⅰ'], ['tactic-build-2161', '招募后勤Ⅲ'],
    ['tactic-fenjin-current-2229', '奋进Ⅱ'], ['tactic-economy-2089', '打秋风'],
    ['tactic-dantiaowang-current-2212', '单挑王'], ['tactic-jingyu-moulue-2-2026', '精于谋略 II'],
  ]
  const view = give(room([action('end','EndPlay')]), list.map(([id, name]) => ({id, name, description:name})))
  const sent = await table(page,view)
  const icons = page.getByRole('group', {name:'我的战法'})
  await expect(icons.locator('.sh-emblem')).toHaveCount(4)
  for (const [width, height] of [[1440,865], [812,375], [390,844]]) {
    await page.setViewportSize({width,height})
    const clipped = await icons.locator('.tactic-name').evaluateAll(labels => labels.filter(el => {
      const box = el.getBoundingClientRect(), parent = el.parentElement!.getBoundingClientRect()
      return el.scrollWidth > el.clientWidth + 1 || box.left < parent.left - 1 || box.right > parent.right + 1
    }).map(el => el.textContent))
    expect(clipped, String(width)).toEqual([])
  }
  await icons.getByRole('button', {name:'查看战法 打秋风'}).tap()
  await expect(page.getByRole('dialog').locator('.sh-emblem')).toHaveCount(4)
  expect(sent).toHaveLength(0)
})

test('可发动战法从圆图直接提交唯一无费用技能',async ({page}) => {
  const view = give(room([action('use','UseProgramSkill',[],[],{skillId:converted.skillId}),action('end','EndPlay')]), [converted])
  const sent = await table(page,view)
  await page.getByRole('button',{name:'发动战法 转化'}).tap()
  await expect.poll(()=>sent.map(i=>i.actionId)).toEqual(['use'])
})

test('山河图装备区只折叠空马格，已装备的坐骑仍能作为技能费用',async ({page}) => {
  const view = give(room([
    action('pay','UseProgramSkill',[],[],{skillId:'one',minCards:1,maxCards:2,cardIds:[1,87]}),
    action('end','EndPlay'),
  ]),[armor])
  view.room.modeId = 'campaign:shanhe-battle'
  const me = view.game!.players[0]
  me.equipment.push({...card(87,'Dilu'),displayName:'的卢',occupiedEquipmentSlot:'DefensiveHorse'})
  me.equipmentSlotCapacities = {DefensiveHorse:2}
  const sent = await table(page,view)
  await expect(page.locator('.gear-slot')).toHaveCount(4)
  await page.locator('[data-skill=one]').tap()
  const mount = page.locator('[data-equipment-id="87"]')
  await mount.tap()
  await expect(mount).toHaveAttribute('aria-pressed','true')
  expect(sent).toHaveLength(0)
  await page.locator('.decision button.primary').tap()
  await expect.poll(() => sent.map(i=>i.cardIds)).toEqual([[87]])
})

for (const count of [44,78]) {
  test('山河图 ' + count + ' 张手牌可逐张点选，选中的牌完整浮出并随窄屏滚动',async ({page}) => {
    const view = give(room([action('attack','Slash',[117],[1]),action('end','EndPlay')]),[armor])
    view.room.modeId = 'campaign:shanhe-battle'
    const me = view.game!.players[0]
    me.hand = Array.from({length:count},(_,i)=>card(i + 101,'Slash'))
    me.handCount = me.hand.length
    const sent = await table(page,view)
    await expect(page.locator('.gear-slot')).toHaveCount(3)
    const picked = page.locator('.hand-card[data-card-id="117"]')
    await picked.tap()
    await expect(picked).toHaveAttribute('aria-pressed','true')
    for (const [width,height] of [[1440,900],[1024,768],[390,844]]) {
      await page.setViewportSize({width,height})
      if (width > 900) {
        await expect.poll(() => page.locator('.hand-card').evaluateAll(cards => cards.filter(card => {
          const r = card.getBoundingClientRect()
          return !card.contains(document.elementFromPoint(r.x + r.width/2,r.y + r.height/2))
        }).length)).toBe(0)
      }
      await expect.poll(() => picked.evaluate(el => {
        const row = el.closest('.hand-window')!, bounds = row.getBoundingClientRect()
        const face = el.querySelector('.card-face')!.getBoundingClientRect()
        const other = row.querySelector('.hand-card[aria-pressed=false]')!.getBoundingClientRect()
        return face.left >= bounds.left - 1 && face.right <= bounds.right + 1 && face.top < other.top &&
          face.width <= el.getBoundingClientRect().width + 1
      })).toBe(true)
    }
    expect(sent).toHaveLength(0)
  })
}

for (const response of [false,true]) {
  test((response ? '响应' : '出牌') + '时可在战法图标选择、撤销并重新选用转化牌',async ({page}) => {
    const skillId = converted.skillId
    const view = give(response ? room([
      action('choice:normal','Choice',[1]),
      action('choice:as','Choice',[2],[],{skillId,playedCardKind:'Slash'}),
      action('choice:pass','Choice',[],[],{isDecline:true}),
    ],'RespondSlash') : room([
      action('attack','Slash',[1],[1]),
      action('as','Slash',[2],[1],{skillId,playedCardKind:'Slash'}),action('end','EndPlay'),
    ]), [...Array<ShanheTactic>(23).fill(armor),converted])
    if (response) view.game!.pendingDecision!.choices = view.actions.map((a):PromptChoice => ({
      id:{value:a.id.slice(7)},label:a.label,description:'',targets:[],contentIds:[],cards:a.fixedCardIds,
      parameters:a.skillId ? {'conversion-skill-id':skillId} : {},
    }))
    const sent = await table(page,view)
    const icon = page.getByRole('button',{name:'发动战法 转化'})
    await expect(icon).toBeVisible()
    await expect(page.getByRole('button',{name:'展开战法'})).toBeVisible()
    const card = page.locator('.hand-card[data-card-id="2"]')
    await icon.tap()
    await expect(icon).toHaveAttribute('aria-pressed','true')
    await page.getByRole('button',{name:'展开战法'}).tap()
    await expect(icon).toHaveAttribute('aria-pressed','true')
    await card.tap()
    await page.getByRole('button',{name:'取消',exact:true}).tap()
    await expect(icon).toHaveAttribute('aria-pressed','false')
    expect(sent).toHaveLength(0)
    await icon.tap()
    await card.tap()
    await page.locator('.decision button.primary').tap()
    await expect.poll(()=>sent.map(i=>i.actionId)).toEqual([response ? 'choice:as' : 'as'])
  })
}

for (const count of [6,12]) {
  test(count + ' 项战法与起手牌操作分开，选择换牌和取消不误发战法',async ({page}) => {
    const swaps = Array.from({length:20},(_,i) => action('choice:swap' + i,'Choice',[1]))
    const view = give(room([action('confirm','Choice'),action('reroll','Choice'),...swaps],'OpeningHand'),
      Array<ShanheTactic>(count).fill(counter))
    view.game!.pendingDecision!.choices = swaps.map(a => ({
      id:{value:a.id.slice(7)},label:a.label,description:'',targets:[],contentIds:[],cards:a.fixedCardIds,
      parameters:{action:'replace',kind:'Slash'},
    }))
    const sent = await table(page,view)
    const rack = page.getByRole('group',{name:'我的战法'})
    await expect(rack.locator('[data-tactic]')).toHaveCount(count === 6 ? 6 : 3)
    for (const [width,height] of [[1440,880],[1060,650],[812,375],[390,844]]) {
      await page.setViewportSize({width,height})
      await page.getByRole('button',{name:'按牌名换牌'}).tap()
      const list = page.locator('.opening-hand .action-options')
      await expect(list.getByRole('button')).toHaveCount(swaps.length)
      const menu = (await list.boundingBox())!
      const row = (await rack.boundingBox())!
      expect(menu.y + menu.height <= row.y || menu.x + menu.width <= row.x).toBe(true)
      await page.getByRole('button',{name:'取消换牌'}).tap()
    }
    expect(sent).toHaveLength(0)
  })
}

for (const count of [11,24]) {
  test(count + ' 项战法按实际取得顺序翻阅，折叠、翻页与滚轮不提交游戏指令',async ({page}) => {
    const gains = Array.from({length:count}, (_,i) => ({...armor,id:'tactic-' + i}))
    const sent = await table(page,give(room([action('end','EndPlay')]),gains))
    const rack = page.getByRole('group',{name:'我的战法'})
    const badges = rack.locator('[data-tactic]')
    const next = rack.getByRole('button',{name:'下一组战法'})
    const prev = rack.getByRole('button',{name:'上一组战法'})
    if (count > 11) {
      await expect(badges).toHaveCount(3)
      await rack.getByRole('button',{name:'展开战法'}).click()
      await expect(badges).toHaveCount(11)
      await expect(prev).toBeDisabled()
      await next.click()
      await expect(badges.first()).toHaveAttribute('data-tactic','tactic-11')
      await next.click()
      await expect(next).toBeDisabled()
      await expect(badges.last()).toHaveAttribute('data-tactic','tactic-23')
      await prev.click()
      await expect(badges.first()).toHaveAttribute('data-tactic','tactic-11')
      await rack.getByRole('button',{name:'收起战法'}).click()
      await expect(badges).toHaveCount(3)
      await rack.getByRole('button',{name:'展开战法'}).click()
    } else {
      await expect(badges).toHaveCount(11)
      await expect(rack.locator('button:not([data-tactic])')).toHaveCount(0)
    }
    await page.setViewportSize({width:320,height:568})
    await expect(next).toBeVisible()
    await badges.first().hover()
    await page.mouse.wheel(0,120)
    await expect(badges.first()).toHaveAttribute('data-tactic','tactic-1')
    await prev.click()
    await expect(badges.first()).toHaveAttribute('data-tactic','tactic-0')
    expect(sent).toHaveLength(0)
  })
}

for (const count of [2,8,12]) {
  test(count + ' 人桌的多战法单行展开，不挡手牌、座位和操作区',async ({page}) => {
    const gains = Array.from({length:12}, (_,i) => i % 2 ? armor : counter)
    const view = give(room([action('end','EndPlay')]), gains)
    view.game!.players.push(...Array.from({length:count-2},(_,i)=> player(i+2)))
    const sent = await table(page,view)
    const rack = page.getByRole('group',{name:'我的战法'})
    const badges = rack.locator('[data-tactic]')
    await expect(badges).toHaveCount(3)
    await rack.getByRole('button',{name:'展开战法'}).tap()
    await expect(badges).toHaveCount(11)
    const positions = await badges.evaluateAll(list => list.map(b => b.getBoundingClientRect()))
    expect(new Set(positions.map(p=>p.y)).size).toBe(1)
    expect(positions[0].x).toBeLessThan(positions[10].x)
    for (const [width,height] of [[2010,1206],[1440,900],[1060,640],[1024,768],[812,375],[480,320],[390,844],[320,568]]) {
      await page.setViewportSize({width,height})
      await expect.poll(() => rack.evaluate(r => {
        const a = r.getBoundingClientRect()
        return [...document.querySelectorAll('.dock,.station .face,.station .info-button,.decision button,.sort-hand,.live-record')].filter(e => {
          const b = e.getBoundingClientRect()
          return b.width && b.height && b.left < a.right && b.right > a.left && b.top < a.bottom && b.bottom > a.top
        }).map(e => e.className)
      }),String(width)).toEqual([])
      const dock = (await page.locator('.dock').boundingBox())!
      expect(dock.y + dock.height).toBeLessThanOrEqual(height + 1)
    }
    await rack.getByRole('button',{name:'下一组战法'}).tap()
    await badges.last().tap()
    await expect(page.getByRole('dialog')).toContainText('当前战法')
    expect(sent).toHaveLength(0)
  })
}
