import { expect, test, type Page } from '@playwright/test'
import { action, card, player, room } from './fixtures'
import type { RoomInput, RoomView, Suit } from '../src/game/protocol'

function item(id:number,kind:string,displayName:string,suit:Suit,rank:number,occupiedEquipmentSlot?:string) {
  const rankText = ({1:'A',11:'J',12:'Q',13:'K'} as Record<number,string>)[rank] ?? String(rank)
  return {...card(id,kind,suit),displayName,rank,rankText,occupiedEquipmentSlot}
}

async function board(page:Page,view:RoomView) {
  const sent:RoomInput[] = []
  const id = view.room.id = '719578'
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(roomId=>sessionStorage.setItem('card.seat',
    JSON.stringify({roomId,seat:0,token:'a'.repeat(64)})),id)
  await page.route('**/api/rooms/'+id,r=>r.fulfill({json:view}))
  await page.routeWebSocket('**/stream',ws=>ws.onMessage(()=>ws.send(JSON.stringify(view))))
  await page.route('**/api/rooms/'+id+'/input',r=>{
    sent.push(r.request().postDataJSON())
    return r.fulfill({json:{accepted:true,view:{...view,version:view.version+1}}})
  })
  await page.goto('/')
  await expect(page.locator('.gear')).toBeVisible()
  return sent
}

test('八人桌装备固定四槽，牌面点数和马匹距离各自显示，点装备查详情',async ({page})=>{
  const view = room([action('end','EndPlay')])
  const players = view.game!.players
  for (let i=2;i<8;i++) players.push({...player(i),equipment:[]})
  players[0].equipment = [
    item(6,'Dawan','大宛','Spade',13,'OffensiveHorse'),
    item(5,'BaguaFormation','八卦阵','Club',2,'Armor'),
  ]
  players[1].equipment = [
    item(9,'OffensiveHorse','赤兔','Heart',5,'OffensiveHorse'),
    item(7,'SilverLion','白银狮子','Club',1,'Armor'),
    item(8,'Hualiu','骅骝','Diamond',13,'DefensiveHorse'),
  ]
  const sent=await board(page,view)
  const mine=page.locator('.gear-slot'),theirs=page.locator('.equipped')
  await expect(mine).toHaveText(['武器','八卦阵2♣','防御坐骑','-1大宛K♠'])
  await expect(theirs.locator('.equipped-row')).toHaveText(['白银狮子A♣','+1骅骝K♦','-1赤兔5♥'])
  await expect(theirs.locator('.red')).toHaveText(['K♦','5♥'])
  const black=mine.locator('small').first()
  expect(await black.evaluate(el=>getComputedStyle(el).color.match(/\d+/g)?.every(x=>Number(x)<80))).toBe(true)
  await expect.poll(()=>mine.locator('img').evaluateAll(images=>images.filter(i=>i instanceof HTMLImageElement && i.naturalWidth).length)).toBe(2)
  for (const [width,height] of [[2010,1206],[1280,740],[812,375],[390,844]]) {
    await page.setViewportSize({width,height})
    await expect.poll(()=>theirs.evaluate(el=>{
      const r=el.getBoundingClientRect(), fighter=el.closest('.fighter')!
      const face=fighter.querySelector('.face')!.getBoundingClientRect()
      const health=fighter.querySelector('.vitals')!.getBoundingClientRect()
      return r.left>=face.left && r.right<=health.left && Math.abs(r.bottom-face.bottom)<2
    }),{message:'装备不盖体力，贴齐画像下沿 '+width}).toBe(true)
    const clipped=await page.locator('.equipment-strip').evaluateAll(rows=>rows.filter(row=>{
      const r=row.getBoundingClientRect(), name=row.querySelector('.equipment-name')!,pip=row.querySelector('small')!
      return name.scrollWidth>name.clientWidth+1 || pip.getBoundingClientRect().right>r.right+1 || pip.clientHeight<3
    }).map(row=>row.textContent))
    expect(clipped,String(width)).toEqual([])
  }
  await theirs.click()
  await expect(page.getByRole('dialog')).toContainText('白银狮子')
  await page.keyboard.press('Escape')
  await mine.nth(1).click()
  await expect(page.getByRole('dialog')).toContainText('八卦阵')
  expect(sent).toHaveLength(0)
})

test('武器范围不替代点数，扩容、废除和无图装备保留；宝物仍可启动',async ({page})=>{
  const view=room([action('treasure','UseEquipmentEffect',[],[],{equipmentKind:'WoodenOx'}),action('end','EndPlay')])
  const me=view.game!.players[0]
  me.equipmentSlotCapacities={Weapon:2,Armor:0}
  me.equipment=[
    item(24,'WoodenOx','木牛流马','Diamond',5,'Treasure'),
    item(25,'FiveElementsFan','五行鹤翎扇','Heart',10,'Weapon'),
    item(26,'QinglongCrescentBlade','青龙偃月刀','Spade',12),
  ]
  const sent=await board(page,view)
  const slots=page.locator('.gear-slot')
  await expect(slots).toHaveCount(6)
  await expect(slots.nth(0)).toHaveText('4五行鹤翎扇10♥')
  await expect(slots.nth(1)).toHaveText('3青龙偃月刀Q♠')
  await expect(slots.nth(2)).toHaveAttribute('title','防具栏已废除')
  await expect(slots.nth(5)).toHaveText('木牛流马5♦')
  await expect(page.locator('.gear [data-fx-card-id="25"]')).toBeVisible()
  await slots.nth(5).click()
  await expect.poll(()=>sent.map(i=>i.actionId)).toEqual(['treasure'])
})

test('未装备宝物时仍可从手牌正常安装，废除后留出被禁用的槽位',async ({page})=>{
  const view=room([action('wear','Equip',[4]),action('end','EndPlay')])
  const me=view.game!.players[0]
  me.equipment=[]
  me.hand[3]=item(4,'WoodenOx','木牛流马','Diamond',5)
  const sent=await board(page,view)
  await expect(page.locator('.gear-slot')).toHaveCount(4)
  await page.locator('.hand-card[data-card-id="4"]').click()
  await page.locator('.decision .primary').click()
  await expect.poll(()=>sent.map(i=>i.actionId)).toEqual(['wear'])
  me.equipmentSlotCapacities={Treasure:0}
  await page.reload()
  await expect(page.locator('.gear-slot')).toHaveCount(5)
  await expect(page.locator('.gear-slot.abolished')).toHaveAttribute('title','宝物栏已废除')
})

test('双将长姓名和手牌数避开五件装备，横竖屏均能点到装备和手牌',async ({page})=>{
  const view=room([action('end','EndPlay')])
  const players=view.game!.players
  for (let i=2;i<8;i++) players.push({...player(i),equipment:[]})
  Object.assign(players[1],{
    factionId:'shu',generalName:'界诸葛亮',secondaryGeneralId:'classic:zhao-yun',
    secondaryGeneralName:'界赵云',isSecondaryGeneralPublic:true,
  })
  players[1].equipment=[
    item(7,'SilverLion','白银狮子','Club',1,'Armor'),
    item(8,'Hualiu','骅骝','Diamond',13,'DefensiveHorse'),
    item(9,'OffensiveHorse','赤兔','Heart',5,'OffensiveHorse'),
    item(10,'BlackIronChain','乌铁锁链','Club',10,'Weapon'),
    item(11,'WoodenOx','木牛流马','Diamond',5,'Treasure'),
  ]
  await board(page,view)
  const opponent=page.locator('.station .fighter.dual')
  for (const [width,height] of [[1280,740],[360,740],[812,375]]) {
    await page.setViewportSize({width,height})
    await expect.poll(()=>opponent.evaluate(el=>{
      const rect=(selector:string)=>el.querySelector(selector)!.getBoundingClientRect()
      const gear=rect('.equipped')
      return rect('.hand-peek-trigger').bottom<=gear.top && rect('.fighter-nameplate').bottom<=gear.top &&
        rect('.vitals').left>=gear.right
    }),{message:'装备行和双将操作区不重叠 '+width}).toBe(true)
    await opponent.locator('.hand-peek-trigger').click({trial:true})
    await opponent.locator('.equipped').click({trial:true})
  }
})
