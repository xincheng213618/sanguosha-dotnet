import { expect, test, type Page } from '@playwright/test'
import { action, card, room } from './fixtures'
import type { LanAction, PromptChoice, RoomInput, RoomView } from '../src/game/protocol'

const longhun = 'ol:longhun'
const jinzhi = 'wushuang:skill-3252'
const wusheng = 'classic:wusheng'
const end = action('end','EndPlay')
const hand = (page:Page,id:number) => page.locator('.hand-card[data-card-id="'+id+'"]')
const skill = (page:Page,name:string) => page.locator('.skill-rail').getByRole('button',{name,exact:true})
const confirm = (page:Page) => page.locator('.decision .primary')
const cancel = (page:Page) => page.getByRole('button',{name:'取消',exact:true})

function duel(actions:LanAction[],id:string,name:string,kind='PlayCard') {
  const v = room(actions,kind)
  Object.assign(v.room,{id:'949412',modeId:'wushuang:solo',modeName:'单骑无双',capacity:2,ai:0})
  const extraSkillIds = id === jinzhi ? [id] : []
  v.game!.wushuang = {
    seat:0,level:1,experience:0,experienceToNextLevel:2,tokens:1,extraSkillIds,tacticIds:[],
    offers:[],purchasedOffers:[],canShop:false,rerollCost:1,levelUpCost:1,remainingMilliseconds:600000,
    revision:v.game!.revision,firstNormalSeat:0,extraSkillCapacity:2,freeRerolls:0,
    replaceableOriginalSkillIds:[],phase:'Closed',windowId:1,isLocked:false,
  }
  const me = v.game!.players[0]
  me.skills = [{id,name,description:'详细说明'}]
  me.wushuangExtraSkillIds = extraSkillIds
  me.hand = [card(1,'Slash','Diamond'),card(2,'Dodge','Heart'),card(3,'Slash','Club'),card(4,'Peach','Diamond')]
  return v
}

// Test rare published card sets at the Web input boundary. A choice must bind
// to its original action, not a command reconstructed from a label or suit.
async function show(page:Page,view:RoomView,next?:RoomView) {
  const sent:RoomInput[] = []
  const {id} = view.room
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(roomId => sessionStorage.setItem('card.seat',JSON.stringify({
    roomId,seat:0,token:'a'.repeat(64),
  })),id)
  await page.route('**/api/rooms/'+id,r => r.fulfill({json:view}))
  await page.routeWebSocket('**/stream',ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route('**/api/rooms/'+id+'/input',async route => {
    sent.push(route.request().postDataJSON())
    if (next) {
      next.version = view.version + 1
      next.game!.revision = view.game!.revision + 1
      next.game!.pendingDecision!.revision = next.game!.revision
      next.game!.pendingDecision!.promptId.value++
      view = next
      next = undefined
    }
    await route.fulfill({json:{accepted:true,view}})
  })
  await page.goto('/')
  await expect(page.locator('.decision')).toBeVisible()
  return sent
}

test('单骑龙魂点击技能即选牌，单张和同花色双张都直接锁定唯一目标',async ({page}) => {
  const fire = {skillId:longhun,playedCardKind:'FireSlash'}
  const view = duel([
    action('normal','Slash',[1],[1]),action('a','Slash',[1],[1],fire),action('b','Slash',[4],[1],fire),
    action('pair','UseProgramSkill',[],[],{...fire,minCards:2,maxCards:2,cardIds:[1,4],
      selectedCardsSameSuit:true,minTargets:1,maxTargets:1,targetSeats:[1]}),end,
  ],longhun,'龙魂')
  const sent = await show(page,view)
  const target = page.locator('.station .face')
  const use = skill(page,'龙魂')
  await use.click()
  await expect(use).toHaveAttribute('aria-pressed','true')
  await expect(page.locator('.decision')).toContainText('至多两张同花色')
  await expect(page.locator('.action-options')).toHaveCount(0)
  await expect(hand(page,2)).toHaveAttribute('aria-disabled','true')
  await hand(page,1).click()
  await expect(target).toHaveAttribute('aria-pressed','true')
  await expect(confirm(page)).toBeEnabled()
  await hand(page,4).click()
  await expect(target).toHaveAttribute('aria-pressed','true')
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(2)
  await expect(page.locator('.action-options')).toHaveCount(0)
  await cancel(page).click()
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(0)
  await use.click()
  await hand(page,4).click()
  await hand(page,1).click()
  expect(sent).toEqual([])
  await confirm(page).click()
  await expect.poll(()=>sent.map(i=>[i.actionId,i.cardIds,i.targetSeats])).toEqual([['pair',[4,1],[1]]])
})

test('单骑锦织先按本次费用选同色牌，够数才可选择基本牌，取消不提交',async ({page}) => {
  const prepare = (sets:number[][]) => duel([...sets.flatMap(ids => ['FireSlash','Alcohol'].map(kind =>
    action(kind+ids.join('-'),'UseProgramSkill',[],[],{
      skillId:jinzhi,playedCardKind:kind,cardIds:ids,minCards:ids.length,maxCards:ids.length,
      targetSeats:kind==='FireSlash'?[1]:[],minTargets:kind==='FireSlash'?1:0,maxTargets:kind==='FireSlash'?1:0,
    }))),end],jinzhi,'锦织')
  const sent = await show(page,prepare([[1],[2],[3]]),prepare([[1,2],[1,4],[2,4]]))
  const use = skill(page,'锦织')
  const options = page.locator('.action-options button')
  const output = (kind:string) => options.filter({has:page.locator('[data-kind="'+kind+'"]')})
  await expect(options).toHaveCount(0)
  await use.click()
  await expect(options).toHaveCount(0)
  await hand(page,3).click()
  await expect(options).toHaveCount(2)
  await output('Alcohol').click()
  await confirm(page).click()
  await expect.poll(()=>sent.map(i=>[i.actionId,i.cardIds])).toEqual([['Alcohol3',[3]]])
  await expect(use).toHaveAttribute('aria-pressed','false')
  await use.click()
  await expect(page.locator('.decision')).toContainText('0 / 2')
  await hand(page,2).click()
  await expect(options).toHaveCount(0)
  await expect(hand(page,3)).toHaveAttribute('aria-disabled','true')
  await expect(confirm(page)).toBeDisabled()
  await cancel(page).click()
  await use.click()
  await hand(page,2).click()
  await hand(page,1).click()
  await expect(options).toHaveCount(2)
  await expect(confirm(page)).toBeDisabled()
  await output('FireSlash').click()
  await expect(page.locator('.station .face')).toHaveAttribute('aria-pressed','true')
  expect(sent).toHaveLength(1)
  await confirm(page).click()
  await expect.poll(()=>sent.map(i=>[i.actionId,i.cardIds,i.targetSeats])).toEqual([
    ['Alcohol3',[3],[]],['FireSlash1-2',[2,1],[1]],
  ])
})

test('单骑武圣不和普通杀争抢确认，转换从技能栏进入',async ({page}) => {
  const view = duel([
    action('native','Slash',[1],[1],{playedCardKind:'FireSlash'}),
    action('converted','Slash',[1],[1],{skillId:wusheng,playedCardKind:'Slash'}),
    action('as-slash','Slash',[2],[1],{skillId:wusheng,playedCardKind:'Slash'}),end,
  ],wusheng,'武圣')
  view.game!.players[0].hand[0] = card(1,'FireSlash','Diamond')
  const sent = await show(page,view)
  await hand(page,1).click()
  await expect(confirm(page)).toBeEnabled()
  await expect(page.locator('.action-options')).toHaveCount(0)
  await cancel(page).click()
  await skill(page,'武圣').click()
  await expect(page.locator('.decision')).not.toContainText(/是否发动|详细说明|结束/)
  await expect(hand(page,3)).toHaveAttribute('aria-disabled','true')
  await hand(page,2).click()
  await expect(page.locator('.station .face')).toHaveAttribute('aria-pressed','true')
  await expect(page.locator('.action-options')).toHaveCount(0)
  expect(sent).toEqual([])
  await confirm(page).click()
  await expect.poll(()=>sent.map(i=>[i.actionId,i.cardIds,i.targetSeats])).toEqual([['as-slash',[],[]]])
})

test('响应时取消龙魂保留原闪与放弃选项，双张只提交原响应句柄',async ({page}) => {
  const asDodge = {skillId:longhun,playedCardKind:'Dodge'}
  const view = duel([
    action('choice:normal','Choice',[2]),action('choice:one','Choice',[3],[],asDodge),
    action('choice:two','Choice',[3,4],[],asDodge),action('choice:pass','Choice',[],[],{isDecline:true,label:'放弃打出闪'}),
  ],longhun,'龙魂','RespondDodge')
  view.game!.players[0].hand[3] = card(4,'Peach','Club')
  view.game!.pendingDecision!.choices = view.actions.map((a):PromptChoice => ({
    id:{value:a.id.slice(7)},label:a.label,description:a.label,cards:a.fixedCardIds,targets:[],contentIds:[],
    parameters:a.skillId ? {'conversion-skill-id':a.skillId} : {},
  }))
  const sent = await show(page,view)
  const use = skill(page,'龙魂')
  const decline = page.getByRole('button',{name:'放弃打出闪'})
  await use.click()
  await hand(page,3).click()
  await expect(confirm(page)).toBeEnabled()
  await expect(decline).toHaveCount(0)
  await cancel(page).click()
  await expect(decline).toBeEnabled()
  await expect(hand(page,2)).toHaveClass(/playable/)
  await use.click()
  await hand(page,4).click()
  await expect(confirm(page)).toBeDisabled()
  await hand(page,3).click()
  expect(sent).toEqual([])
  await confirm(page).click()
  await expect.poll(()=>sent.map(i=>[i.actionId,i.cardIds])).toEqual([['choice:two',[]]])
})
