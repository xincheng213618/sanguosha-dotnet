import { expect, test, type Page } from '@playwright/test'
import { loadArtwork } from '../src/art'
import { voiceFor, voicesForGeneral, type Voice } from '../src/voices'
import type { BattleCue } from '../src/game/protocol'
import type { Preferences } from '../src/preferences'
import { action, room } from './fixtures'

const generalId = 'boundary:xu-sheng'
const skillId = 'boundary:pojun'
const actor = { generalId, generalName:'界徐盛', portraitKey:'boundary-xu-sheng',
  skills:[{id:skillId,contentId:skillId,name:'破军',description:''}] }
const skill:BattleCue = {sequence:4, revision:15, sourceSeat:0, actorName:actor.generalName, targetSeats:[1],
  kind:'Skill', label:'破军', skillId, nature:'Normal'}
const death:BattleCue = {sequence:17, revision:15, sourceSeat:0, actorName:actor.generalName, targetSeats:[0],
  kind:'Death', label:'阵 亡', nature:'Normal'}
const openBook = async (page:Page) => {
  await page.getByRole('button',{name:'武将图鉴',exact:true}).click()
  await page.getByLabel('搜索武将或技能').fill('界徐盛')
  await page.locator('[data-general="boundary:xu-sheng"]').click()
  await page.getByRole('button',{name:'台词',exact:true}).click()
  await expect(page.locator('.voice-row')).toHaveCount(5)
}

test('界徐盛的七段录音能解码，图鉴可逐句试听，勾选仅在保存时生效',async ({page}) => {
  const previews:string[] = []
  page.on('response',r=>{if (r.url().includes('/api/voices/') && r.ok()) previews.push(r.url())})
  await page.goto('/')
  await openBook(page)
  const rows=page.locator('.voice-row')
  await expect(rows.locator('[role=checkbox][aria-checked=true]')).toHaveCount(2)
  await expect(page.getByText('当前皮肤',{exact:true})).toHaveCount(2)
  await expect(rows.filter({hasText:'犯大吴疆土者'})).toHaveCount(1)
  await expect(rows.filter({hasText:'若敢来犯'})).toHaveCount(1)
  for (const name of ['破军','阵亡语音']) {
    await page.locator('.voice-book').getByRole('button',{name,exact:true}).click()
    const count = name === '破军' ? 5 : 2
    await expect(rows).toHaveCount(count)
    for (let i=0;i<count;i++) {
      const line = rows.nth(i)
      await line.getByRole('button',{name:/^试听/}).click()
      await expect(line).toHaveAttribute('data-playing','true')
      await expect.poll(()=>new Set(previews).size).toBe(i+1+(count===2 ? 5 : 0))
    }
  }
  await page.getByRole('button',{name:'破军',exact:true}).click()
  const alt = rows.filter({hasText:'破军杀将'}).getByRole('checkbox')
  await alt.check()
  await page.keyboard.press('Escape')
  await expect(page.locator('.voice-book')).toHaveCount(0)
  await page.getByRole('button',{name:'台词',exact:true}).click()
  await expect(alt).not.toBeChecked()
  await alt.check()
  await page.getByRole('checkbox',{name:'当前皮肤台词优先'}).check()
  await page.getByRole('button',{name:'保存',exact:true}).click()
  await page.reload()
  await openBook(page)
  await expect(alt).toBeChecked()
  await expect(page.getByRole('checkbox',{name:'当前皮肤台词优先'})).toBeChecked()
  await page.getByRole('button',{name:'恢复默认'}).click()
  await expect(alt).not.toBeChecked()
  const decoded = await page.evaluate(async () => {
    const ctx = new AudioContext()
    try {
      const catalog:Voice[] = await (await fetch('/api/voices')).json()
      return await Promise.all(catalog.filter(v=>v.generalId==='boundary:xu-sheng').map(async v=>{
        const response=await fetch('/api/voices/'+v.id)
        const buffer=await ctx.decodeAudioData(await response.arrayBuffer())
        return [buffer.duration,buffer.getChannelData(0).some(f=>Math.abs(f)>.05)]
      }))
    } finally { await ctx.close() }
  })
  expect(decoded).toHaveLength(7)
  for (const [seconds,audible] of decoded) { expect(seconds).toBeGreaterThan(1); expect(audible).toBe(true) }
})

test('破军与阵亡只匹配公开界徐盛，勾选不能串用另外的技能、版本或暗将', async ({baseURL,request}) => {
  const fetchFromHost = globalThis.fetch
  try {
    globalThis.fetch = (path,init) => fetchFromHost(new URL(String(path),baseURL),init)
    await loadArtwork()
  } finally { globalThis.fetch = fetchFromHost }
  const all:Voice[] = await (await request.get('/api/voices')).json()
  const catalog = voicesForGeneral(all,generalId)
  expect(catalog).toHaveLength(7)
  const game = room([]).game!
  const player = Object.assign(game.players[0],actor)
  const prefs = {skins:{},voiceSelections:{}} as Preferences
  const play = (cue:BattleCue) => voiceFor(all,cue,game,prefs)
  expect(play(skill)).toMatchObject({generalId,skillId,skinId:'classic',role:'skill'})
  expect(play(death)).toMatchObject({generalId,skinId:'classic',role:'death'})
  const alt=catalog.find(v=>v.skinName.includes('破军杀将'))!
  const direct=play(skill)!
  const saved={groups:{'skill:破军':[alt.id],'death':[] as string[]},preferSkin:false}
  prefs.voiceSelections[generalId]=saved
  expect(play(skill)).toBe(alt)
  expect(play(death)).toBeUndefined()
  saved.groups.death.push(alt.id)
  expect(play(death)).toBeUndefined()
  saved.groups['skill:破军'].push(direct.id)
  saved.preferSkin=true
  for (let i=0;i<4;i++) expect(play({...skill,sequence:i})).toBe(direct)
  player.isGeneralPublic=false
  expect(play(skill)).toBeUndefined()
  player.isGeneralPublic=true
  for (const other of ['classic:xu-sheng','mou:xu-sheng','card:anniversary-jie-xu-sheng']) {
    player.generalId=other
    prefs.voiceSelections[other]=saved
    expect(play(skill)).toBeUndefined()
    expect(voicesForGeneral(all,other).some(v=>v.generalId===generalId)).toBe(false)
  }
})

for (const effects of [false,true]) test('界徐盛破军与阵亡在牌桌启动真实的配音声道，特效'+(effects?'开启':'关闭'),async ({page})=>{
  const view = room([action('attack','Slash',[1],[1]),action('end','EndPlay')])
  const id=view.room.id='922537'
  Object.assign(view.game!.players[0],actor)
  await page.addInitScript(({roomId,effects})=>{
    sessionStorage.setItem('card.seat',JSON.stringify({roomId,seat:0,token:'b'.repeat(64)}))
    localStorage.setItem('card.profile',JSON.stringify({effects,sounds:true,voices:true,music:false,cardVolume:0,effectVolume:0}))
    const durations:number[]=[]
    Reflect.set(window,'voiceDurations',durations)
    const original=AudioBufferSourceNode.prototype.start
    AudioBufferSourceNode.prototype.start=function(...args) {
      original.apply(this,args)
      durations.push(this.buffer!.duration)
    }
  },{roomId:id,effects})
  const catalog:Voice[]=await (await page.request.get('/api/voices')).json()
  const played:Voice[]=[]
  page.on('request',r=>{
    const file=catalog.find(line=>r.url().endsWith('/api/voices/'+line.id))
    if(file) played.push(file)
  })
  let emit!:()=>void
  await page.route('**/api/rooms/'+id,r=>r.fulfill({json:view}))
  await page.routeWebSocket('**/stream',ws=>ws.onMessage(()=>{
    emit=()=>ws.send(JSON.stringify(view))
    emit()
  }))
  await page.goto('/')
  await expect(page.locator('.decision')).toBeVisible()
  await expect.poll(()=>!!emit).toBe(true)
  await page.locator('.hand-card[data-card-id="1"]').click()
  const heard=()=>page.evaluate(()=>Reflect.get(window,'voiceDurations') as number[])
  function send(...cues:BattleCue[]) { view.version++; view.cues.push(...cues); emit() }
  // A skill can be grouped between the attack and its secondary draw.
  send({...skill,kind:'Card',skillId:undefined,cardKind:'Slash',label:'杀',sequence:3},skill,
    {...skill,kind:'Draw',skillId:undefined,drawCount:1,label:'摸牌',targetSeats:[0],sequence:5})
  await expect.poll(heard).toHaveLength(1)
  expect(played[0]).toMatchObject({generalId,skillId,skinId:'classic',role:'skill'})
  send(death)
  await expect.poll(heard).toHaveLength(2)
  expect(played[1]).toMatchObject({generalId,skinId:'classic',role:'death'})
  expect((await heard())[1]).toBeGreaterThan(6)
})
