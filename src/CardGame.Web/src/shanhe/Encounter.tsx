import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { Shield } from 'lucide-react'
import { factions, portrait } from '../art'
import { Modal } from '../Controls'
import { clean, read, report, useJourney } from './api'
import type { Combatant, Encounter, Expedition, Formation, MapNode } from './protocol'
import { Inspect } from './Inspect'
import './Encounter.css'

const art = '/art/Shanhe/Encounter/'
type Unit = Combatant | NonNullable<Formation['transition']>
type Spoils = Pick<Formation, 'victoryGold' | 'healAfterVictory' | 'rewardHints'>

function openingHand(person: Combatant) {
  return person.openingHandSize ?? (person.startingHand?.length ?? 4) + person.initialHandBonus
}

function Portrait({ person, role }: { person: Unit; role?: string }) {
  const { profile } = useJourney()
  const g = person.general
  const src = portrait(g.id, profile.prefs.skins, g.portraitKey)
  const body = 'enemyIndex' in person ? person.combatant : person
  const max = 'maxHp' in person ? person.maxHp : g.baseHp + person.maxHpBonus
  const hp = person.hp ?? max
  return <span className="recon-card" data-faction={g.factionId}>
    {src.startsWith('/art/lobby-') ? <span className="recon-glyph">{g.name[0]}</span>
      : <img className="recon-face" src={src} alt=""/>}
    <span className="recon-name">
      <b>{factions[g.factionId ?? '']}</b>
      <strong style={{ fontSize: Math.min(1, 6.5 / g.name.length) + 'em' }}>{g.name}</strong>
      {!('enemyIndex' in person) && <small>{openingHand(person) + (person.startingCards?.length ?? 0)}/{max}</small>}
    </span>
    {role && <img className="recon-role" src={art + (role === '主帅' ? 'figure_cool_master.png' : 'figure_cool_winger.png')} alt={role}/>}
    {!!body?.initialArmor && <span className="recon-armor"><Shield/>{body.initialArmor}</span>}
    <span className={'recon-life' + (max > 9 ? ' two-digits' : '') + (hp <= 1 ? ' critical' : hp === 2 ? ' wounded' : '')}
      role="img" aria-label={'体力 ' + hp + '/' + max}>
      {max > 5 ? <><i/>{hp}/{max}</> : Array.from({ length: max }, (_, i) => <i key={i} className={i >= hp ? 'empty' : ''}/>)}
    </span>
  </span>
}

function Dossier({ person, label, army, role }: { person: Unit; label: string; army: Formation; role?: string }) {
  const g = person.general
  const body = 'enemyIndex' in person ? person.combatant : person
  const max = 'maxHp' in person ? person.maxHp : g.baseHp + person.maxHpBonus
  return <div className="recon-profile">
    <div>
      <Portrait person={person} role={role}/>
      <b>{g.name}</b><small>{label}{role && ' · ' + role}</small>
    </div>
    <div>{[...g.skills, ...body?.skills ?? []].map((skill, i) =>
      <div key={i}><b>{skill.name}</b><p>{skill.description}</p></div>)}
      <b>出战属性</b>
      <p>体力 {person.hp ?? max}/{max}{!!body?.initialArmor && '　护甲 ' + body.initialArmor}</p>
      {'enemyIndex' in person ?
        <p>{army.enemies[person.enemyIndex]?.general.name}体力耗尽后原位换将，补牌 {person.drawCards} 张，中断当前回合并由首领开始新回合。</p> : <>
          <p>起手 {openingHand(person)} 张{person.startingHand?.length ? '（固定 ' + person.startingHand.join('、') + '）' : ''}</p>
          {!!person.startingCards?.length && <p>额外起手牌　{person.startingCards.join('、')}</p>}
        </>}
      {!!person.equipment?.length && <p>{'enemyIndex' in person ? '转换时自动装备' : '初始装备'}　{person.equipment.join('、')}</p>}
      {body && <p>摸牌阶段摸牌数　{2 + body.drawBonus}<br/>出牌阶段出杀次数　{1 + body.slashBonus}</p>}
      {!!body?.extraDamage && <p>造成伤害 +{body.extraDamage}</p>}
      {!!body?.armorRecoveryPerRound && <p>每轮恢复 {body.armorRecoveryPerRound} 护甲
        {body.armorRecoveryCap > 0 && '，至多 ' + body.armorRecoveryCap + ' 点'}</p>}
      {army.initiative && <p>先手角色　{army.initiative}</p>}
    </div>
  </div>
}

function Enemy({ army, index, minor, known }: { army: Formation; index: number; minor: boolean; known: boolean }) {
  const person = army.enemies[index]
  const label = (index + 1) + '号敌席'
  const role = known ? person.boss ? '主帅' : '前锋' : undefined
  const title = label + ' · ' + (role ?? '') + person.general.name
  const details = <Dossier person={person} label={label} army={army} role={role}/>
  return <div className={'sh-member' + (minor ? ' recon-minor' : '')}>
    <Inspect className="recon-person" title={title} details={details}>
      <Portrait person={person} role={role}/>
    </Inspect>
    {!minor && <div className="recon-skills">
      {[...person.general.skills, ...person.skills].map((skill, i) =>
        <Inspect key={i} className="recon-skill" title={skill.name + ' · ' + title}
          details={<><b>{skill.name}</b><p>{skill.description}</p></>}>{skill.name}</Inspect>)}
    </div>}
  </div>
}

function Roster({ name, children, trio }: { name: string; children: ReactNode; trio?: boolean }) {
  const line = useRef<HTMLDivElement>(null)
  const [prev, enablePrev] = useState(false)
  const [next, enableNext] = useState(false)
  useLayoutEffect(() => {
    const strip = line.current!
    const update = () => {
      enablePrev(strip.scrollLeft > 1)
      enableNext(strip.scrollLeft + strip.clientWidth < strip.scrollWidth - 1)
    }
    const observer = new ResizeObserver(update)
    observer.observe(strip)
    strip.addEventListener('scroll', update)
    return () => { observer.disconnect(); strip.removeEventListener('scroll', update) }
  }, [children])
  function move(direction: number) {
    const strip = line.current!
    strip.scrollBy({ left: direction * strip.clientWidth * .75 })
  }
  return <div className="recon-roster">
    <div ref={line} role="group" aria-label={name}
      className={'recon-line' + (trio ? ' recon-trio' : '')}>{children}</div>
    {prev && <button className="recon-prev" aria-label={name + '上一页'} onClick={() => move(-1)}/>}
    {next && <button className="recon-next" aria-label={name + '下一页'} onClick={() => move(1)}/>}
  </div>
}

function Army({ army }: { army: Formation }) {
  // Older hosts only emit true for a verified commander. False alone doesn't
  // prove a source role. Keep each unverified seat full size, even duplicates.
  const grouped = army.enemies.some(member => member.boss)
  const known = grouped || !!army.verifiedRoles
  const seats = army.enemies.map((_, index) => index)
  const main = grouped ? seats.filter(i => army.enemies[i].boss) : seats
  const front = grouped ? seats.filter(i => !army.enemies[i].boss) : []
  return <>
    <Roster name={'敌军 ' + army.enemies.length + ' 人'} trio={main.length === 3 && known}>
      {main.map(i => <Enemy key={i} army={army} index={i} minor={false} known={known}/>)}
    </Roster>
    {!!front.length && <div className="recon-vanguard">
      <img alt="敌方阵容" src={art + 'roguelike_fight_right_title.png'}/>
      <Roster name="前锋阵容">
        {front.map(i => <Enemy key={i} army={army} index={i} minor known={known}/>)}
      </Roster>
    </div>}
  </>
}

function Features({ army }: { army: Formation }) {
  const stage = army.transition
  return <div className="recon-features">
    {army.terrain && <Inspect className="recon-tag" title={'地形 · ' + army.terrain}
      details={<><b>{army.terrain}</b><p>{army.terrainRule}</p></>}>地形 · {army.terrain}</Inspect>}
    {stage && <Inspect className="recon-tag" title={'二阶段 · ' + stage.general.name}
      details={<Dossier person={stage} label="二阶段" army={army}/>}>二阶段 · {stage.general.name}</Inspect>}
    {army.allies.map((ally, i) => <Inspect key={i} className="recon-tag"
      title={(i + 1) + '号同行 · ' + ally.general.name} details={<Dossier person={ally} label={(i + 1) + '号同行'} army={army}/>}>
      同行 · {ally.general.name}</Inspect>)}
  </div>
}

function Rewards({ loot }: { loot: Spoils }) {
  const hints = loot.rewardHints ?? []
  const gold = loot.victoryGold
  const heal = loot.healAfterVictory ?? 0
  const summary = hints.filter(h => h.includes('选一') || h.includes('技能栏'))
  const details = <>
    <b>过关奖励</b>
    {gold != null && <p>基础铜币 ×{gold}</p>}
    {heal > 0 && <p>战后回复 {heal} 点体力</p>}
    {hints.map((h, i) => <p key={i}>{h}</p>)}
    {!!summary.length && <small>候选数量与品质提升按所持战法结算。</small>}
  </>
  return <section className="recon-loot" aria-label="过关奖励">
    <Inspect title="过关奖励" details={details} className="recon-loot-title">过关奖励</Inspect>
    <div className="recon-items">
      {gold != null && <Inspect title={'基础铜币 ×' + gold} className="recon-item" details={details}>
        <span><img src={art + '14021801.png'} alt=""/><strong>×{gold}</strong></span>铜币
      </Inspect>}
      {summary.map((hint, i) => {
        const [name, count] = hint.split(' · ')
        const slot = name.includes('技能栏')
        const type = name.includes('战法') ? 2 : name.includes('技能') ? 3 : /卡牌|装备|手牌/.test(name) ? 4 : 0
        const grade = name.match(/^(普通|稀有|史诗|传说)/)?.[0] ?? ''
        const label = slot ? name.replace('额外技能栏 ', '技能槽') : name.slice(grade.length)
        return <Inspect key={i} title={hint} className="recon-item" details={details}>
          <span data-grade={grade}>
            {slot ? <img src="/art/Shanhe/2293.png" alt=""/> : <>
              <img src="/art/Shanhe/reward_tili.png" alt=""/>
              <img className="recon-category" src={'/art/Wushuang/rogue_award_type_icon_' + type + '.png'} alt=""/>
              {count && !hints.includes('先选一个奖励类别') && <strong>×1</strong>}
            </>}
          </span>
          {label}{count && <small>{count.replaceAll(' ', '')}</small>}
        </Inspect>
      })}
    </div>
    <div className="recon-footnotes">
      {hints.filter(h => !summary.includes(h)).map((h, i) => <span key={i}>{h}</span>)}
      {heal > 0 && <span>战后回复 {heal} 点体力</span>}
    </div>
  </section>
}

function Field({ title, story, hint, army, loot, travel, error }: {
  title: string; story: string; hint?: string; army?: Formation; loot?: Spoils; travel: () => void; error?: string
}) {
  const { busy } = useJourney()
  const retry = !!army?.attemptNumber
  const heading = title.split(' · ')
  // Troop encounter names can include a suffix already shown on the portrait.
  if (heading.length > 1 && army?.enemies.some(e => e.general.name === heading.at(-1))) heading.pop()
  return <section className={'sh-recon' + (army?.enemies.some(p => p.boss) && army.enemies.some(p => !p.boss) ? ' recon-grouped' : '')}>
    <div className="recon-scroll">
      <h2 aria-label={title}>{heading.join(' · ')}</h2>
      <div className="recon-story">
        {hint && <p className="recon-hint">{hint}</p>}
        <p>{story}</p>
        {army && <Features army={army}/>}
      </div>
      {loot && <Rewards loot={loot}/>}
    </div>
    <div className="recon-force">
      {army ? <Army army={army}/> : <p role={error ? 'alert' : 'status'}>{error || '正在探查敌情…'}</p>}
      <button className="recon-challenge" aria-label={retry ? '重新挑战' : '进入战斗'}
        disabled={busy || !army} onClick={travel}>{retry ? '重新挑战' : '挑战'}</button>
    </div>
  </section>
}

export function Recon({ node, close, travel, hint }: {
  node: MapNode; close: () => void; travel: () => void; hint?: string
}) {
  const { view } = useJourney()
  const [result, show] = useState<{ query: string; data?: Encounter; error?: string }>()
  const query = new URLSearchParams({ node: node.id, version: view.version }).toString()
  useEffect(() => {
    const cancel = new AbortController()
    read<Encounter>('/preview?' + query, cancel.signal).then(data => show({ query, data })).catch(e => {
      if (!cancel.signal.aborted) show({ query, error: report(e) })
    })
    return () => cancel.abort()
  }, [query])
  const { data, error } = result?.query === query ? result : {}
  return <Modal title={node.name} close={close} size={'sh-encounter' + (node.kind === 'BossBattle' ? ' boss' : '')}>
    <Field title={data?.name || clean(node.name)} story={data?.story || node.description}
      hint={hint} army={data?.formation} loot={data} travel={travel} error={error}/>
  </Modal>
}

export function BattleRetry({ run }: { run: Expedition }) {
  const { act } = useJourney()
  const pending = run.pending!
  return <div className={'sh-pending' + (run.currentKind === 'BossBattle' ? ' boss' : '')}>
    <Field title={pending.encounterName || run.currentName || '战前整备'}
      story={run.storyText} hint={pending.attemptNumber ? '已挑战 ' + pending.attemptNumber + ' 次。重试恢复入关时的体力、铜币和构筑，本关内的交易与消耗重置。重新洗牌后可换起手牌。' : undefined}
      army={pending} loot={pending.rewardHints ? pending : undefined} travel={() => act({ operation: 'begin' })}/>
  </div>
}
