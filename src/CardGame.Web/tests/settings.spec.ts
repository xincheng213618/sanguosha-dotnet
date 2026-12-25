import { expect, test, type Page } from '@playwright/test'
import type { PromptChoice, RoomInput, RoomView } from '../src/game/protocol'
import { action, room } from './fixtures'

async function settings(page:Page, tab = '牌局') {
  await page.getByRole('button',{name:'设置',exact:true}).click()
  const dialog = page.getByRole('dialog',{name:'游戏设置'})
  await dialog.getByRole('button',{name:tab,exact:true}).click()
  return dialog
}

async function connect(page:Page, initial:RoomView) {
  const roomId = initial.room.id = '889630'
  const sent:RoomInput[]=[]
  let current = initial
  let send!:(view:RoomView)=>void
  await page.addInitScript(roomId=>{
    sessionStorage.setItem('card.seat',JSON.stringify({roomId,seat:0,token:'4'.repeat(64)}))
    if (!localStorage.getItem('card.profile')) localStorage.setItem('card.profile',JSON.stringify({effects:false}))
  },roomId)
  await page.route('**/api/rooms/'+roomId,r=>r.fulfill({json:current}))
  await page.route('**/api/rooms/'+roomId+'/input',r=>{
    sent.push(r.request().postDataJSON())
    return r.fulfill({json:{accepted:true,view:current}})
  })
  await page.routeWebSocket('**/stream',ws=>ws.onMessage(()=>{
    send = view=>ws.send(JSON.stringify(view))
    send(current)
  }))
  await page.goto('/')
  await expect(page.locator('.decision')).toBeVisible()
  await expect.poll(()=>!!send).toBe(true)
  return {sent, update(view:RoomView){
    view.room.id = roomId
    view.version = current.version + 1
    view.game!.revision = view.game!.pendingDecision!.revision = current.game!.revision + 1
    view.game!.pendingDecision!.promptId.value = current.game!.pendingDecision!.promptId.value + 1
    current = view
    send(view)
  }}
}

test('详细设置三页都在视口内，音量与快捷面板同步',async ({page})=>{
  await page.goto('/')
  const dialog = await settings(page,'基础')
  if (await page.evaluate(()=>document.fullscreenEnabled)) {
    const mode=dialog.getByRole('combobox',{name:'游戏窗口'})
    await mode.selectOption('full')
    await expect.poll(()=>page.evaluate(()=>!!document.fullscreenElement)).toBe(true)
    await mode.selectOption('window')
    await expect.poll(()=>page.evaluate(()=>!!document.fullscreenElement)).toBe(false)
  }
  for (const [width,height] of [[1024,760],[390,740],[812,375],[320,568]]) {
    await page.setViewportSize({width,height})
    for (const name of ['牌局','其他','基础']) {
      await dialog.getByRole('button',{name,exact:true}).click()
      await expect(dialog.getByRole('button',{name:'完成'})).toBeInViewport({ratio:.98})
      const panel=dialog.getByRole('region',{name:name+'设置'})
      await expect(panel).toBeVisible()
      expect(await panel.evaluate(s=>s.scrollWidth-s.clientWidth)).toBeLessThanOrEqual(1)
    }
  }
  await dialog.getByRole('slider',{name:'武将配音'}).fill('35')
  await dialog.getByRole('button',{name:'其他'}).click()
  await dialog.getByRole('switch',{name:/配音不重叠/}).click()
  await dialog.getByRole('button',{name:'完成'}).click()
  await page.getByRole('button',{name:'快捷音量'}).click()
  await page.getByText('更多设置').click()
  await expect(page.getByRole('slider',{name:'武将配音'})).toHaveValue('35')
  await expect(page.getByRole('checkbox',{name:/配音不重叠/})).not.toBeChecked()
})

test('可关闭唯一目标预选和双击，技能提示只在悬停时出现，重载与恢复牌局设置',async ({page})=>{
  const view=room([action('slash','Slash',[1],[1]),action('end','EndPlay')])
  view.game!.players[0].skills=[{id:'classic:wusheng',name:'武圣',description:'将一张红色牌当杀使用。'}]
  const {sent}=await connect(page,view)
  const hand=page.locator('.hand-card[data-card-id="1"]')
  const target=page.locator('.station .face').first()
  const skill=page.locator('.skill-button[data-skill="classic:wusheng"]')
  await expect(skill).not.toHaveAttribute('title')
  await hand.click()
  await expect(target).toHaveAttribute('aria-pressed','true')
  await page.keyboard.press('Escape')
  const dialog=await settings(page)
  await dialog.getByRole('switch',{name:'自动选择目标'}).click()
  await dialog.getByRole('switch',{name:'双击快速确认'}).click()
  await dialog.getByRole('switch',{name:'技能详细提示'}).click()
  await dialog.getByRole('button',{name:'完成'}).click()
  await page.reload()
  await expect(skill).toHaveAttribute('title','将一张红色牌当杀使用。')
  await expect(page.locator('.decision')).not.toContainText('将一张红色牌')
  await hand.click()
  await expect(target).toHaveAttribute('aria-pressed','false')
  await expect(page.locator('.decision button.primary')).toBeDisabled()
  await target.dblclick()
  await expect(target).toHaveAttribute('aria-pressed','true')
  await expect(page.locator('.decision button.primary')).toBeEnabled()
  await page.keyboard.press('Escape')
  await settings(page)
  await dialog.getByRole('button',{name:'恢复牌局默认设置'}).click()
  await expect(dialog.getByRole('switch',{name:'双击快速确认'})).toBeChecked()
  await dialog.getByRole('button',{name:'完成'}).click()
  await expect(skill).not.toHaveAttribute('title')
  await hand.click()
  await expect(target).toHaveAttribute('aria-pressed','true')
  expect(sent).toEqual([])
})

function response(name:string,mode:'dodge'|'bagua'|'conversion'|'two'|'slash') {
  const skillId='classic:longdan'
  const dodge=mode==='dodge'||mode==='bagua'
  const option=(id:string,response:string,cards:number[],skill?:string):PromptChoice=>({
    id:{value:id},cards,targets:[],contentIds:[],description:id,label:id,
    parameters:skill?{response,'conversion-skill-id':skill}:{response},
  })
  const choices=[dodge?option('dodge','dodge',[2]):mode==='conversion'?option('convert','slash',[2],skillId):option('slash','slash',[1]),
    option('hit','take-damage',[])]
  if (mode==='two') choices.push(option('thunder','slash',[3]))
  if (mode==='bagua') choices.push(option('activate','bagua',[]),option('pass','bagua-skip',[]))
  const view=room(choices.map(c=>action('choice:'+c.id.value,'Choice',c.cards,[],{
    label:name,skillId:c.parameters['conversion-skill-id'],isDecline:['hit','pass'].includes(c.id.value),
  })),dodge?'RespondDodge':'RespondSlash')
  Object.assign(view.game!.pendingDecision!,{choices,prompt:name})
  if (mode==='conversion') view.game!.players[0].skills=[{id:skillId,name:'龙胆',description:'闪当杀'}]
  return view
}

test('智能选牌只预选唯一实体杀闪，取消不反选，八卦、龙胆及多张牌仍由玩家决定',async ({page})=>{
  const {sent,update}=await connect(page,response('请打出闪','dodge'))
  const selected=page.locator('.hand-card[aria-pressed=true]')
  await expect(selected).toHaveCount(0)
  const dialog=await settings(page)
  await dialog.getByRole('switch',{name:'智能选牌'}).click()
  await dialog.getByRole('button',{name:'完成'}).click()
  await expect(selected).toHaveAttribute('data-card-id','2')
  await selected.click()
  await expect(selected).toHaveCount(0)
  update(response('万箭齐发','bagua'))
  await expect(page.locator('.decision .hint')).toContainText('八卦阵')
  await expect(selected).toHaveCount(0)
  update(response('龙胆转换','conversion'))
  await expect(page.locator('.decision .hint')).toHaveText('龙胆转换')
  await expect(selected).toHaveCount(0)
  update(response('两张杀','two'))
  await expect(page.locator('.decision .hint')).toHaveText('两张杀')
  await expect(selected).toHaveCount(0)
  update(response('打出杀','slash'))
  await expect(selected).toHaveAttribute('data-card-id','1')
  expect(sent).toHaveLength(0)
  await page.locator('.decision button.primary').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:slash'])
})
