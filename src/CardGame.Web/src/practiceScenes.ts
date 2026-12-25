import type { BattleCue, CardSnapshot, PlayerSnapshot } from './game/protocol'
import type { VisibleTable } from './game/visible'
import { schedule } from './effects/timeline'

export const roster = [
  ['guan-yu','关羽','武圣',4], ['zhou-yu','周瑜','英姿',3], ['diao-chan','貂蝉','离间',3], ['zhao-yun','赵云','龙胆',4],
  ['cao-cao','曹操','奸雄',4], ['sun-shangxiang','孙尚香','结姻',3], ['lu-bu','吕布','无双',4], ['zhuge-liang','诸葛亮','观星',3],
] as const
export const effects = ['出牌','普通杀','火杀','雷杀','闪','桃','技能','阵亡'] as const
export const tricks = ['万箭齐发','铁索连环','火攻','无懈可击','桃园结义','南蛮入侵','五谷丰登','顺手牵羊','过河拆桥','判定'] as const
export const settlements = [
  '决斗回杀','八卦判闪','八卦失手','火攻弃牌','火攻放弃','双重无懈',
  '闪电转移','连环传导','翻面复原','万箭应答','南蛮应答','桃园回复',
] as const
type Settlement = typeof settlements[number]
export type Effect = typeof effects[number] | typeof tricks[number] | Settlement
export function isSettlement(effect: Effect): effect is Settlement {
  return settlements.some(s => s === effect)
}
const cards: CardSnapshot[] = [
  { id:1, kind:'Slash', suit:'Spade', rank:7, rankText:'7', displayName:'杀' },
  { id:2, kind:'FireSlash', suit:'Heart', rank:10, rankText:'10', displayName:'火杀' },
  { id:3, kind:'ThunderSlash', suit:'Club', rank:5, rankText:'5', displayName:'雷杀' },
  { id:4, kind:'Dodge', suit:'Diamond', rank:11, rankText:'J', displayName:'闪' },
  { id:5, kind:'Peach', suit:'Heart', rank:6, rankText:'6', displayName:'桃' },
  { id:6, kind:'DrawTwo', suit:'Heart', rank:8, rankText:'8', displayName:'无中生有' },
]
const trickCards: CardSnapshot[] = [
  { id:7, kind:'ArrowBarrage', suit:'Heart', rank:1, rankText:'A', displayName:'万箭齐发' },
  { id:8, kind:'IronChain', suit:'Club', rank:10, rankText:'10', displayName:'铁索连环' },
  { id:9, kind:'FireAttack', suit:'Heart', rank:2, rankText:'2', displayName:'火攻' },
  { id:10, kind:'Nullification', suit:'Spade', rank:11, rankText:'J', displayName:'无懈可击' },
  { id:11, kind:'PeachGarden', suit:'Heart', rank:1, rankText:'A', displayName:'桃园结义' },
  { id:12, kind:'BarbarianAssault', suit:'Club', rank:7, rankText:'7', displayName:'南蛮入侵' },
  { id:13, kind:'FiveGrains', suit:'Heart', rank:4, rankText:'4', displayName:'五谷丰登' },
  { id:14, kind:'Snatch', suit:'Spade', rank:3, rankText:'3', displayName:'顺手牵羊' },
  { id:15, kind:'Dismantlement', suit:'Club', rank:12, rankText:'Q', displayName:'过河拆桥' },
]

export function scene(effect: Effect, source: number, target: number) {
  const trick = trickCards.find(c => c.displayName === effect)
  const showTransfers = effect === '五谷丰登' || effect === '顺手牵羊' || effect === '过河拆桥'
  const hand = showTransfers ? trickCards.slice(-6) : trick || effect === '判定' ? trickCards.slice(0,6) : cards
  const players = roster.map(([id,name,skill],seat): PlayerSnapshot => ({
    seat, name: skill, isHuman: seat === 0, role: seat === 4 ? 'Lord' : seat === 0 ? 'Rebel' : null,
    isRoleRevealed: seat === 4, generalId: 'classic:' + id, generalName: name, portraitKey: id, isGeneralPublic: true,
    hp: seat === target ? effect === '阵亡' ? 1 : 3 : 4, maxHp: 4, isAlive: true,
    hasAlcoholEffect: false, isChained: false, handCount: seat === 0 ? hand.length : 4, hand: seat === 0 ? hand : [],
    equipment: [], judgment: [],
  }))
  const initial: VisibleTable = { players, log: [], current: source, viewer:0 }
  const cues: BattleCue[] = []
  function issue(kind: string, actor: number, label: string, details: Partial<BattleCue> = {}) {
    cues.push({kind, actorName: players[actor]?.generalName ?? '', label, nature:'Normal', revision:1, sequence:cues.length+1,
      sourceSeat:actor, targetSeats:[target], ...details})
  }
  const nature = effect === '火杀' ? 'Fire' : effect === '雷杀' ? 'Thunder' : 'Normal'
  if (isSettlement(effect)) {
    settlement(effect, source, target, players, issue)
    const publicCards = cues.filter(c => c.publicCard)
    const own = publicCards.filter(c => c.sourceSeat === 0 && (c.kind === 'Card' || c.kind === 'Response'))
      .map(c => c.publicCard!)
    const rest = [...cards, ...trickCards].filter(c => !publicCards.some(event => event.publicCard?.id === c.id))
    players[0].hand = [...own, ...rest].slice(0, 6)
  } else if (trick) {
    const all = players.map(p => p.seat)
    const targetSeats = effect === '桃园结义' || effect === '五谷丰登' ? all :
      effect === '万箭齐发' || effect === '南蛮入侵' ? all.filter(id => id !== source) :
      effect === '铁索连环' ? [target,(target + 1) % all.length] : [target]
    issue(effect === '无懈可击' ? 'Response' : 'Card',source,effect,{cardKind:trick.kind,publicCard:trick,targetSeats})
    if (effect === '五谷丰登') {
      // Include a crowded hand, a normal hand and a genuinely public card in
      // the same exercise. Rewinding before a pick hides that card again.
      if (source !== 0) {
        const hp = roster[source][3]
        Object.assign(players[source], { handCount:15, hp, maxHp:hp, handLimit:hp, slashCount:0, slashLimit:1 })
      }
      const pool = [...cards, trickCards[0], trickCards[1]]
      if (source !== 0) pool[0] = {...pool[0],suit:'Club'}
      issue('PublicReveal', -1, effect, { targetSeats:[], harvest:{stage:'Open', key:1, cards:pool} })
      const order = source === 0 ? [4,2,5,3,0,6,7,1] : [0,2,5,3,4,6,7,1]
      for (const [i, slot] of order.entries()) {
        issue('CardTransfer', -1, '获得【' + pool[slot].displayName + '】', {
          targetSeats:[(source + i) % all.length], harvest:{stage:'Pick', key:1, slot},
        })
      }
      issue('PublicReveal', -1, effect, { targetSeats:[], harvest:{stage:'Close', key:1} })
    } else if (effect === '顺手牵羊' || effect === '过河拆桥') {
      const take = effect === '顺手牵羊'
      const field: CardSnapshot = take
        ? { id:16, kind:'BaguaFormation', suit:'Club', rank:2, rankText:'2', displayName:'八卦阵' }
        : { id:17, kind:'Indulgence', suit:'Heart', rank:6, rankText:'6', displayName:'乐不思蜀' }
      if (take) players[target].equipment = [field]
      else players[target].judgment = [field]
      issue(take ? 'CardTransfer' : 'CardDiscard', target, (take ? '获得' : '弃置') + '【' + field.displayName + '】', {
        originSeat:source, originZone:take ? 'Equipment' : 'Judgment', targetSeats:take ? [source] : [],
        publicCard:field, publicCardId:field.id, cardKind:field.kind,
      })
    }
  } else if (effect === '判定') {
    issue('Judgment',target,'闪电 · ♠7',{cardKind:cards[0].kind, publicCard:cards[0]})
  } else if (effect === '技能') issue('Skill', source, roster[source][2])
  else {
    const card = cards[effect === '火杀' ? 1 : effect === '雷杀' ? 2 : effect === '桃' ? 4 : effect === '出牌' ? 5 : 0]
    issue('Card', source, card.displayName, { cardKind:card.kind, publicCard:card, nature, targetSeats: effect === '出牌' ? [] : [target] })
    if (effect === '闪') issue('Response', target, '打出闪', {cardKind:'Dodge', publicCard:cards[3], targetSeats:[]})
    else if (effect === '桃') issue('Recovery', source, '+1', {hpDelta:1, remainingHp:4})
    else if (effect === '出牌') issue('Draw', source, '摸牌', {drawCount:2, targetSeats:[source]})
    else {
      issue('Damage', source, '−1', {hpDelta:-1, remainingHp:players[target].hp-1, nature})
      if (effect === '阵亡') issue('Death', target, '阵亡')
    }
  }
  // Keep step navigation and the motion-free player on the director's
  // cue boundaries, including the final animation tail.
  let next = 0
  const beats = cues.map(cue => {
    const beat = schedule(cue, next)
    next = beat.next
    return beat
  })
  const duration = Math.max(...beats.map(b => b.end))
  return {initial, cues, beats, duration, showTransfers:showTransfers || isSettlement(effect)}
}

// Samples are ordered public events, using the same shape as the room feed.
// The viewer only gets their own launch cards. No other hand is constructed.
function settlement(effect: Settlement, source: number, target: number, players: PlayerSnapshot[],
    issue: (kind: string, actor: number, label: string, details: Partial<BattleCue>) => void) {
  const [slash, fire, , dodge, peach] = cards
  const [arrows, chain, attack, counter, garden, army, , , dismantle] = trickCards
  const duel: CardSnapshot = { id:18, kind:'Duel', displayName:'决斗', suit:'Spade', rank:1, rankText:'A' }
  const defense: CardSnapshot = { id:16, kind:'BaguaFormation', displayName:'八卦阵', suit:'Club', rank:2, rankText:'2' }
  const delay: CardSnapshot = { id:17, kind:'Indulgence', displayName:'乐不思蜀', suit:'Heart', rank:6, rankText:'6' }
  const order = players.map((_,i) => (source + i) % players.length)
  const others = order.slice(1)
  const neighbour = others[(others.indexOf(target) + 1) % others.length]
  function use(card: CardSnapshot, seats = [target]) {
    issue('Card', source, card.displayName, { cardKind:card.kind, publicCard:card, targetSeats:seats })
  }
  function answer(seat: number, card: CardSnapshot, details: Partial<BattleCue> = {}) {
    issue('Response', seat, '打出' + card.displayName, { cardKind:card.kind, publicCard:card, targetSeats:[], ...details })
  }
  function damage(seat: number, nature = 'Normal') {
    issue('Damage', source, '−1', { targetSeats:[seat], hpDelta:-1, remainingHp:players[seat].hp - 1, nature })
  }
  switch (effect) {
    case '决斗回杀':
      use(duel)
      answer(target, {...slash, id:19, rank:8, rankText:'8'}, {duelOpponentSeat:source})
      answer(source, slash, {duelOpponentSeat:target})
      damage(target)
      break
    case '八卦判闪':
    case '八卦失手': {
      players[target].equipment = [defense]
      const red = effect === '八卦判闪'
      const result = red ? peach : cards[2]
      use(slash)
      issue('Judgment', target, '八卦阵 · 判定中', {judgmentStage:'Requested', judgmentTitle:'八卦阵', judgmentOutcome:'发动八卦阵'})
      issue('Judgment', target, red ? '八卦阵 · ♥6' : '八卦阵 · ♣5', {
        judgmentStage:'Resolved', judgmentTitle:'八卦阵', judgmentOutcome:red ? '红色 · 判定成功' : '黑色 · 判定失败',
        cardKind:result.kind, publicCard:result,
      })
      if (red) issue('Response', target, '视为打出闪', {cardKind:'Dodge', targetSeats:[]})
      else damage(target)
      break
    }
    case '火攻弃牌':
    case '火攻放弃': {
      const paid = effect === '火攻弃牌'
      use(attack)
      // The reveal is the public suit and type only, even when scrubbing
      // back from a later damage event. Payment is a separate fact.
      issue('PublicReveal', target, '展示【杀】', {cardKind:'Slash', revealedSuit:'Spade', originSeat:source, targetSeats:[]})
      issue('FireAttackResult', source, paid ? '火攻 · 弃置同花色牌' : '火攻 · 未支付', {
        cardKind:'FireAttack', fireAttackPayment:paid ? 'Discard' : 'None',
      })
      if (paid) damage(target, 'Fire')
      break
    }
    case '双重无懈': {
      players[target].judgment = [delay]
      use(dismantle)
      answer(target, counter, {chainDepth:1, effectCardKind:dismantle.kind, effectNullified:true, targetSeats:[target]})
      answer(source, {...counter, id:20, suit:'Club', rank:12, rankText:'Q'},
        {chainDepth:2, effectCardKind:dismantle.kind, effectNullified:false, targetSeats:[target]})
      issue('CardDiscard', target, '弃置【乐不思蜀】', {
        originSeat:source, originZone:'Judgment', targetSeats:[], cardKind:delay.kind, publicCardId:delay.id, publicCard:delay,
      })
      break
    }
    case '闪电转移':
      players[source].judgment = [{id:21, kind:'Lightning', displayName:'闪电', suit:'Spade', rank:1, rankText:'A'}]
      issue('Judgment', source, '闪电 · ♥6', {
        judgmentStage:'Resolved', judgmentTitle:'闪电', judgmentOutcome:'未命中', targetSeats:[source],
        cardKind:peach.kind, publicCard:peach,
      })
      issue('LightningTransfer', source, '闪电转移', {cardKind:'Lightning'})
      break
    case '连环传导': {
      const linked = [target, neighbour]
      use(chain, linked)
      for (const seat of linked) issue('ChainState', source, '横置', {targetSeats:[seat], isChained:true})
      use(fire)
      for (const seat of linked) issue('ChainState', source, '解除连环', {targetSeats:[seat], isChained:false})
      damage(target, 'Fire')
      issue('ChainPropagation', source, '连环传导', {
        actorName:players[target].generalName, originSeat:target, targetSeats:[neighbour], nature:'Fire',
      })
      damage(neighbour, 'Fire')
      break
    }
    case '翻面复原':
      issue('FaceState', target, '翻至背面', {isFaceDown:true})
      issue('FaceState', target, '翻回正面', {isFaceDown:false})
      break
    case '万箭应答':
    case '南蛮应答': {
      const volley = effect === '万箭应答'
      use(volley ? arrows : army, others)
      for (const [i, seat] of others.entries()) {
        if (seat === target || i % 2 === 0) {
          const rank = (volley ? 2 : 5) + i
          answer(seat, {...(volley ? dodge : slash), id:30 + i, rank, rankText:rank === 11 ? 'J' : String(rank)})
        } else damage(seat)
      }
      break
    }
    case '桃园回复': {
      players[source].hp = 3
      players[neighbour].hp = 2
      use(garden, order)
      for (const seat of order) {
        const player = players[seat]
        if (player.hp < player.maxHp)
          issue('Recovery', source, '+1', {targetSeats:[seat], hpDelta:1, remainingHp:player.hp + 1})
      }
      break
    }
  }
}
