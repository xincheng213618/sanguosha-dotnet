import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import type { BattleCue } from '../src/game/protocol'
import { action, room } from './fixtures'

// Use a non-musical table cue for every audio endpoint and local file.
const sound = readFileSync(new URL('../../CardGame.Wpf/Assets/Audio/card.wav',import.meta.url))
const open = (page:Page) => page.getByRole('button',{name:'快捷音量'}).click()
const quick = (page:Page) => page.getByRole('group',{name:'快捷音量'})
const prefs = (page:Page) => page.evaluate(() => JSON.parse(localStorage.getItem('card.profile')!))

test('快捷音量收放、分轨静音、旧资料默认值和窄屏保存', async ({page}) => {
  const downloads:string[] = []
  page.on('request',r=> { if (r.url().includes('/api/music/')) downloads.push(r.url()) })
  await page.addInitScript(() => {
    if (!localStorage.getItem('card.profile'))
      localStorage.setItem('card.profile',JSON.stringify({name:'张三',volume:.56,sounds:false,voices:false}))
  })
  await page.setViewportSize({width:390,height:720})
  await page.goto('/')
  await open(page)
  const panel = quick(page)
  await expect(panel).toBeInViewport({ratio:.99})
  await expect(panel.getByRole('slider')).toHaveCount(2)
  await expect(panel.getByRole('slider',{name:'总音量'})).toHaveValue('56')
  await expect(panel.getByRole('slider',{name:'背景音乐'})).toHaveValue('28')
  await panel.getByText('更多设置').click()
  await expect(panel.getByRole('slider')).toHaveCount(5)
  await expect(panel.getByRole('switch',{name:'武将配音'})).not.toBeChecked()
  await panel.getByRole('slider',{name:'卡牌声音'}).fill('33')
  const card = panel.getByRole('switch',{name:'卡牌声音'})
  await card.click()
  expect((await prefs(page)).cardVolume).toBe(0)
  await card.click()
  await panel.getByRole('checkbox').uncheck()
  await panel.getByRole('slider',{name:'其他音效'}).fill('12')
  await page.setViewportSize({width:812,height:375})
  await expect(panel.getByText('收起')).toBeInViewport()
  await panel.getByText('收起').click()
  await page.keyboard.press('Escape')
  await expect(panel).toBeHidden()
  await page.reload()
  await open(page)
  await panel.getByText('更多设置').click()
  await expect(panel.getByRole('slider',{name:'卡牌声音'})).toHaveValue('33')
  await expect(panel.getByRole('slider',{name:'其他音效'})).toHaveValue('12')
  await expect(panel.getByRole('checkbox')).not.toBeChecked()
  expect(downloads).toEqual([])
})

test('分轨音量乘总音量，调整时不重播，默认对局音乐和自选文件可往返切换',async ({page})=>{
  const loads:string[] = []
  await page.route('**/api/music',r=>r.fulfill({json:{lobby:'大厅',battle:'对局'}}))
  await page.route('**/api/music/*',r=>{
    loads.push(r.request().url())
    return r.fulfill({contentType:'audio/wav',body:sound})
  })
  await page.addInitScript(()=>{
    const players = new Set<HTMLMediaElement>()
    const play = HTMLMediaElement.prototype.play
    HTMLMediaElement.prototype.play = function() {
      if (this.loop) players.add(this)
      return play.call(this)
    }
    Object.defineProperty(window,'loops',{get:()=>[...players].filter(p=>!p.paused).map(p=>
      [p.src.startsWith('blob:')?'local':new URL(p.src).pathname,+p.volume.toFixed(4)])})
  })
  const loops = ()=>page.evaluate(()=>Reflect.get(window,'loops'))
  const panel = quick(page)
  await page.goto('/')
  await open(page)
  await panel.getByRole('slider',{name:'背景音乐'}).fill('0')
  await panel.getByRole('switch',{name:'总音量'}).click()
  await panel.getByLabel('选择本地对局音乐').setInputFiles({name:'自选.wav',mimeType:'audio/wav',buffer:sound})
  const battle = panel.getByRole('combobox')
  await expect(battle).toHaveValue('local')
  expect(loads).toEqual([])
  await panel.getByRole('slider',{name:'背景音乐'}).fill('50')
  await expect.poll(loops).toEqual([['/api/music/lobby',.2]])
  await panel.getByRole('slider',{name:'总音量'}).fill('60')
  await expect.poll(loops).toEqual([['/api/music/lobby',.3]])
  await battle.selectOption('default')
  await expect.poll(loops).toEqual([['/api/music/lobby',.3]])
  expect(loads).toHaveLength(1)
  await page.keyboard.press('Escape')
  await page.getByRole('button',{name:'演武场'}).click()
  await expect.poll(loops).toEqual([['/api/music/battle',.3]])
  await page.getByRole('button',{name:'大厅',exact:true}).click()
  await open(page)
  await battle.selectOption('local')
  await page.keyboard.press('Escape')
  await page.getByRole('button',{name:'演武场'}).click()
  await expect.poll(loops).toEqual([['local',.3]])
  await page.keyboard.press('Control+m')
  await expect.poll(loops).toEqual([])
})

test('真实牌桌音频图按轨道缩放，静音轨不请求，重复武将技能开关生效',async ({page})=>{
  const initial=room([action('attack','Slash',[1],[1]),action('end','EndPlay')])
  const id=initial.room.id='880818'
  Object.assign(initial.game!.players[0],{generalId:'classic:guan-yu',portraitKey:'guan-yu',generalName:'关羽',
    skills:[{id:'classic:wu-sheng',name:'武圣',description:''}]})
  await page.addInitScript(roomId=>{
    sessionStorage.setItem('card.seat',JSON.stringify({roomId,seat:0,token:'a'.repeat(64)}))
    localStorage.setItem('card.profile',JSON.stringify({effects:false,sounds:true,music:false,
      volume:.5,cardVolume:.6,effectVolume:0,voiceVolume:0,skins:{'guan-yu':'100201'}}))
    // Observe the live nodes at start without changing playback or device volume.
    const links = new WeakMap<AudioNode,AudioNode>()
    const levels:number[]=[]
    Object.defineProperty(window,'levels',{get:()=>levels})
    const connect = AudioNode.prototype.connect
    Object.defineProperty(AudioNode.prototype,'connect',{value:function(this:AudioNode,...args:unknown[]) {
      if (args[0] instanceof AudioNode) links.set(this,args[0])
      return Reflect.apply(connect,this,args)
    }})
    const start = AudioBufferSourceNode.prototype.start
    AudioBufferSourceNode.prototype.start = function(...args) {
      let next = links.get(this), value = 1
      while (next instanceof GainNode) { value *= next.gain.value; next=links.get(next) }
      levels.push(+value.toFixed(3))
      return start.apply(this,args)
    }
  },id)
  const levels = () => page.evaluate(()=>Reflect.get(window,'levels') as number[])
  let emit!:()=>void
  let voiceLoads=0
  const downloads:string[]=[]
  page.on('request',r=>{
    if (r.resourceType()==='fetch' && (/\.wav(\?|$)/.test(r.url()) || r.url().includes('/api/voices')))
      downloads.push(new URL(r.url()).pathname)
  })
  await page.route('**/api/voices',r=>r.fulfill({json:[{id:'line',role:'skill',skillName:'武圣',
    generalKey:'guan-yu',skinId:'100201',skinName:'默认'}]}))
  await page.route('**/api/voices/line',r=>{
    voiceLoads++
    return r.fulfill({contentType:'audio/wav',body:sound})
  })
  await page.route('**/api/rooms/'+id,r=>r.fulfill({json:initial}))
  await page.routeWebSocket('**/stream',ws=>ws.onMessage(()=>{
    emit=()=>ws.send(JSON.stringify(initial))
    emit()
  }))
  function send(...events:string[]) {
    initial.version++
    for (const kind of events) initial.cues.push({sequence:initial.cues.length+1,kind,sourceSeat:0,targetSeats:[],
      revision:initial.game!.revision,actorName:'关羽',label:'武圣',nature:'Normal',skillId:'classic:wu-sheng'} as BattleCue)
    emit()
  }
  await page.goto('/')
  await expect(page.locator('.decision')).toBeVisible()
  await expect.poll(()=>!!emit).toBe(true)
  const hand=page.locator('.hand-card[data-card-id="1"]')
  await hand.click()
  await expect(hand).toHaveAttribute('aria-pressed','true')
  await open(page)
  const panel = quick(page)
  await page.keyboard.press('Escape')
  await expect(panel).toBeHidden()
  await expect(hand).toHaveAttribute('aria-pressed','true')
  await open(page)
  await panel.getByText('更多设置').click()
  await expect.poll(()=>downloads.some(url=>url.includes('card'))).toBe(true)
  expect(downloads.some(url=>url.includes('voices') || url.includes('hit'))).toBe(false)
  send('Card')
  await expect.poll(levels).toContain(.3)
  await panel.getByRole('slider',{name:'其他音效'}).fill('40')
  await panel.getByRole('slider',{name:'武将配音'}).fill('80')
  await expect.poll(()=>downloads.some(url=>url.includes('hit')) && downloads.includes('/api/voices')).toBe(true)
  await panel.getByRole('switch',{name:'卡牌声音'}).click()
  send('Damage','Skill','Skill')
  await expect.poll(levels).toEqual([.3,.2,.4])
  expect(voiceLoads).toBe(1)
  await panel.getByRole('checkbox').uncheck()
  send('Skill','Skill')
  await expect.poll(levels).toEqual([.3,.2,.4,.4,.4])
  expect(voiceLoads).toBe(3)
  await panel.getByRole('switch',{name:'武将配音'}).click()
  send('Skill','Recovery')
  await expect.poll(levels).toEqual([.3,.2,.4,.4,.4,.2])
  expect(voiceLoads).toBe(3)
})
