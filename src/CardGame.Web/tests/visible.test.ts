import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { centerCards, describe, impact, opening, retainedHands, type VisibleTable } from '../src/game/visible.ts'
import type { BattleCue, PlayerSnapshot } from '../src/game/protocol.ts'
import { card, player } from './fixtures.ts'

function cue(kind: string, extra: Partial<BattleCue> = {}): BattleCue {
  return { sequence: 1, revision: 15, kind, label: '杀', actorName: '关羽',
    sourceSeat: 0, targetSeats: [1], nature: 'Normal', ...extra }
}

test('播放期间只保留前后快照都能确认的公开牌面，不透出后续摸牌', () => {
  const slash = {kind:'Slash',suit:'Club' as const,rank:7,rankText:'7',displayName:'杀'}
  const card = {kind:'Peach',suit:'Heart' as const,displayName:'桃'}
  const before = {1:[slash,slash],2:[card]}
  const after = {1:[slash,card],3:[slash]}
  const publicHands = retainedHands(before,after)
  assert.deepEqual(publicHands,{1:[slash]})
  assert.deepEqual(retainedHands(before,undefined),undefined)
  assert.equal(before[1].length,2)
  assert.equal(after[1].length,2)
  const table: VisibleTable = {players:[player(0),player(1)],current:1,log:[],publicHands,piles:{draw:31,discard:9}}
  const step = impact(table,cue('Draw',{sourceSeat:1,drawCount:2}))
  assert.equal(step.players[1].handCount,6)
  assert.deepEqual(step.players[1].hand,[])
  assert.deepEqual(step.publicHands,{1:[slash]})
  assert.deepEqual(step.piles,{draw:29,discard:9})
})

test('同一批次连续 AI 出牌按落点更新上限，响应不抢计数，额外回合清空旧次数', () => {
  const table:VisibleTable = {players:[player(0),player(1)],current:0,viewer:0,log:[]}
  const counters = {handCount:15,handLimit:3,slashCount:4,slashLimit:1}
  const first = impact(table,cue('Card',{sourceSeat:1,cardKind:'Slash',counters}))
  assert.equal(first.current,1)
  assert.deepEqual(first.players[1],{...player(1),...counters})
  assert.deepEqual(first.players[1].hand,[])
  const reply = impact(first,cue('Response',{sourceSeat:0,cardKind:'Dodge'}))
  assert.equal(reply.current,1)
  assert.equal(reply.players[1].slashCount,4)
  const again = impact(reply,cue('Turn',{sourceSeat:1}))
  assert.equal(again.players[1].handLimit,undefined)
  assert.equal(again.players[1].slashCount,undefined)
  const start = impact(first,cue('Turn',{sourceSeat:1,counters:{handCount:4,handLimit:3}}))
  assert.equal(start.players[1].handCount,4)
  assert.equal(start.players[1].handLimit,3)
  assert.equal(start.players[1].slashCount,undefined)
  assert.equal(impact(start,cue('Draw',{sourceSeat:1,drawCount:2})).players[1].handCount,6)
  const next = impact(again,cue('Card',{sourceSeat:1,cardKind:'Peach',counters:{...counters,handCount:13,slashCount:0}}))
  assert.equal(next.players[1].handCount,13)
  assert.equal(next.players[1].slashCount,0)
})

test('铁索、翻面与闪电转移分别落在自己的演出时点', () => {
  const lightning = card(81,'Lightning')
  const table:VisibleTable = {players:[{...player(0),judgment:[lightning]},player(1)],current:0,log:[]}
  const chain = impact(table,cue('ChainState',{isChained:true}))
  assert.equal(chain.players[1].isChained,true)
  assert.equal(chain.players[0].isChained,false)
  const flip = impact(chain,cue('FaceState',{sequence:2,isFaceDown:true}))
  assert.equal(flip.players[1].isFaceDown,true)
  assert.equal(flip.players[0].judgment.length,1)
  const shift = impact(flip,cue('LightningTransfer',{sequence:3}))
  assert.deepEqual(shift.players[0].judgment,[])
  assert.deepEqual(shift.players[1].judgment,[lightning])
  assert.deepEqual(table.players[0].judgment,[lightning])
  const reset = impact(shift,cue('ChainState',{sequence:4,isChained:false}))
  assert.equal(reset.players[1].isChained,false)
  assert.equal(reset.players[1].isFaceDown,true)
})

test('决斗和无懈只展示同一轮交锋的牌，不跨来源或锦囊拼成三张', () => {
  const duel = cue('Card',{cardKind:'Duel'})
  const a = cue('Response',{sequence:2,sourceSeat:1,duelOpponentSeat:0,cardKind:'Slash'})
  const b = cue('Response',{sequence:3,sourceSeat:0,duelOpponentSeat:1,cardKind:'Slash'})
  const render = (first:BattleCue,prev:BattleCue,last:BattleCue) =>
    centerCards({players:[],current:0,log:[first,prev,last],lastCard:last})
  assert.deepEqual(render(duel,a,b),[duel,a,b])
  assert.deepEqual(render(duel,{...a,duelOpponentSeat:3},b),[duel,b])
  const counter = {...a,cardKind:'Nullification',chainDepth:1,effectCardKind:'Duel'}
  const restore = {...b,cardKind:'Nullification',chainDepth:2,effectCardKind:'Duel'}
  assert.deepEqual(render(duel,counter,restore),[duel,counter,restore])
  assert.equal(render(duel,counter,{...restore,effectCardKind:'Snatch'}).length,1)
  assert.deepEqual(render(duel,{...counter,effectCardKind:'Snatch'},restore),[duel,restore])
})

test('顺手与过拆只移动对应区域的公开牌，暗手牌不使用旧展示或结算后的私有信息', () => {
  const armor = card(7, 'BaguaFormation')
  const trick = card(9, 'Indulgence')
  const mine = {...player(0), generalName:'关羽'}
  const other = {...player(1), generalName:'张飞', equipment:[armor], judgment:[trick]}
  const table: VisibleTable = {players:[mine,other], current:0, viewer:0, log:[]}
  const use = cue('Card',{cardKind:'Snatch',label:'顺手牵羊'})
  const take = cue('CardTransfer',{sequence:2, sourceSeat:1, actorName:'张飞', targetSeats:[0],
    originSeat:0, originZone:'Equipment', publicCard:armor, cardKind:armor.kind, label:'获得【八卦阵】'})
  const discard = cue('CardDiscard',{sequence:3, sourceSeat:1, actorName:'张飞', targetSeats:[],
    originSeat:0, originZone:'Judgment', publicCardId:9, label:'弃置【乐不思蜀】'})
  const final = [{...mine,hand:[...mine.hand,armor,card(41,'Peach')]}, {...other,equipment:[],judgment:[]}]
  const received = impact(impact(table,use),take,final)
  assert.deepEqual(received.players[1].equipment,[])
  assert.deepEqual(received.players[1].judgment,[trick])
  assert.deepEqual(received.players[0].hand,[...mine.hand,armor])
  assert.equal(received.players[0].handCount,5)
  assert.deepEqual(centerCards(received),[use])
  assert.equal(describe(take,table.players),'关羽 从 张飞 处获得【八卦阵】')
  const after = impact(received,discard,final)
  assert.deepEqual(after.players[1].judgment,[])
  assert.equal(after.players[1].handCount,4)
  assert.equal(describe(discard,table.players),'关羽 弃置了 张飞 的【乐不思蜀】')
  assert.deepEqual(impact(table,take).players[0].hand,[...mine.hand,armor])
  const removed = {...take,kind:'CardRemoved',targetSeats:[],label:'【八卦阵】移出游戏'}
  const destroyed = impact(table,removed,final)
  assert.deepEqual(destroyed.players[1].equipment,[])
  assert.deepEqual(destroyed.players[0],mine)
  assert.equal(describe(removed,table.players),'张飞 的【八卦阵】移出游戏')
  assert.equal(describe({...discard,originSeat:undefined},table.players),'张飞 的【乐不思蜀】被弃置')
  const hidden = {...take,sequence:4,originZone:'Hand' as const,publicCard:undefined,cardKind:undefined,label:'获得一张手牌'}
  const stolen = impact(after,hidden,final)
  assert.equal(stolen.players[0].handCount,6)
  assert.equal(stolen.players[1].handCount,3)
  assert.deepEqual(stolen.players[0].hand,[...mine.hand,armor])
  assert.equal(describe(hidden,table.players),'关羽 从 张飞 处获得一张手牌')
  assert.deepEqual(impact({...table,viewer:1},take,final).players[0].hand,mine.hand)
  assert.deepEqual(table.players[1].equipment,[armor])
})

test('选将后连续的 AI 回合在各自命中点更新体力、死亡和身份', () => {
  const final: PlayerSnapshot[] = [player(0), {...player(1), role:'Rebel', isRoleRevealed:true, hp:0, isAlive:false}]
  const burst = [cue('Damage',{hpDelta:-2,remainingHp:1}), cue('Damage',{hpDelta:-1,remainingHp:0}), cue('Death')]
  const table: VisibleTable = { players:opening(final,burst,0), current:0, log:[] }
  assert.equal(table.players[0].role,'Lord')
  assert.equal(table.players[1].role,null)
  assert.equal(table.players[1].hp,3)
  const hit = impact(table,burst[0],final)
  assert.equal(hit.players[1].hp,1)
  const dying = impact(hit,burst[1],final)
  assert.equal(dying.players[1].isAlive,true)
  assert.equal(dying.players[1].role,null)
  const dead = impact(dying,burst[2],final)
  assert.equal(dead.players[1].role,'Rebel')
  assert.equal(dead.players[1].isAlive,false)
  assert.deepEqual(dead.log,burst)
  assert.equal(table.players[1].hp,3)
  assert.equal(final[1].hp,0)
})

test('火攻展示不支付手牌，响应与原牌并排，新回合清桌', () => {
  const start: VisibleTable = {players:[player(0),player(1)], log:[], current:1}
  const fire = cue('Card',{sequence:1,sourceSeat:1,cardKind:'FireAttack'})
  const shown = cue('PublicReveal',{sequence:2,cardKind:'Slash',publicCard:card(1,'Slash')})
  const reveal = impact(impact(start,fire),shown)
  assert.deepEqual(centerCards(reveal), [fire,shown])
  assert.equal(reveal.players[0].hand.length,4)
  assert.equal(reveal.players[0].handCount,4)
  const slash = cue('Card',{sequence:3,cardKind:'Slash'})
  const dodge = cue('Response',{sequence:4,cardKind:'Dodge'})
  const next = impact(reveal, slash)
  assert.deepEqual(centerCards(next), [slash])
  const pair = impact(next,dodge)
  assert.deepEqual(centerCards(pair),[slash,dodge])
  assert.deepEqual(centerCards(impact(pair,cue('Turn',{sequence:5}))),[])
})

test('装备随公开使用牌抵达，不提前展示本批后续装备或其他玩家的手牌', () => {
  const final = [player(0),player(1)]
  final[1].equipment.push(card(12,'StoneAxe'))
  const start: VisibleTable = {players:opening(final,[],0),current:0,log:[]}
  assert.equal(start.players[1].equipment.length,0)
  const equip = cue('Card',{sourceSeat:1,targetSeats:[],cardKind:'Dilu',publicCard:card(7,'Dilu')})
  const result = impact(start,equip,final)
  assert.deepEqual(result.players[1].equipment.map(c => c.id),[7])
  assert.deepEqual(result.players[1].hand,[])
  assert.equal(result.players[1].handCount,4)
  assert.deepEqual(final[1].equipment.map(c => c.id),[7,12])
})

test('判定牌和无公开实体的转化牌不消耗自己的手牌，战报只保留最近的公开动作', () => {
  const start: VisibleTable = {players:[player(0),player(1)],log:[],current:0}
  const judge = cue('Judgment',{cardKind:'Slash',publicCard:card(1,'Slash')})
  const seen = impact(start,judge)
  assert.equal(seen.lastCard,judge)
  assert.equal(seen.players[0].hand.length,4)
  const virtual = impact(seen,cue('Card',{cardKind:'Slash'}))
  assert.equal(virtual.players[0].handCount,4)
  const response = cue('Response',{cardKind:'Dodge',publicCard:card(2,'Dodge')})
  let table = impact(virtual,response)
  assert.equal(table.players[0].handCount,3)
  assert.deepEqual(table.players[0].hand.map(c => c.id),[1,3,4])
  for (let sequence = 4; sequence <= 78; sequence++) table = impact(table,cue('Turn',{sourceSeat:1,sequence}))
  assert.equal(table.lastCard,response)
  assert.equal(table.current,1)
  assert.equal(table.log.length,64)
  assert.equal(table.log[0].sequence,15)
  assert.match(describe(cue('Card',{targetSeats:[0,1]}),table.players,true),/2 名角色/)
})
