import { useEffect, useRef, useState } from 'react'
import { Check, ChevronLeft, ChevronRight, MessageSquareText, Square, Volume2 } from 'lucide-react'
import { factions, portrait, skinChoice } from './art'
import { Modal } from './Controls'
import type { Entry } from './Library'
import type { GeneralSkill } from './game/protocol'
import { readHistory, type HistoryEntry } from './history'
import type { Profile } from './preferences'
import { allVoices, voicesForGeneral, type Voice } from './voices'
import { VoiceBook, useAudition } from './VoiceBook'
import './character.css'

function factionOf(g:Entry) {
  return ['shu','wei','wu','qun','jin','god'].includes(g.factionId || '') ? g.factionId! : 'qun'
}

// A wide health total is shown as a count. Never compress the artwork or crop the top pips.
export function PortraitMarks({ general:g }: { general:Entry }) {
  const faction = factionOf(g)
  const [name,edition] = g.name.split('·')
  const hp = g.initialHp ?? g.baseHp
  const total = g.baseHp
  const prefix = name.match(/^(SP|OL|界|谋|神|势|魔)(?=..)/u)?.[0] ?? ''
  const long = [...name].length >= 5
  return <span className="portrait-marks" data-faction={faction}>
    <span className="portrait-faction" role="img" aria-label={factions[faction]}
      style={{backgroundImage:'url(/art/gallery-faction-'+(faction === 'god' ? 'shen' : faction)+'.png)'}}/>
    <span className="portrait-health" role="img" aria-label={'体力 '+hp+' / '+total} data-numeric={total>5}>
      {total>5 ? <><i/>{hp === total ? total : hp + '/' + total}</> :
        Array.from({length:total}, (_,i) => <i key={i} className={i<hp ? '' : 'empty-pip'}/>)}
    </span>
    <strong data-long={long} data-very-long={[...name].length > 6}>
      {prefix && <em>{prefix}</em>}{name.slice(prefix.length)}
    </strong>
    {(edition || g.variant) && <span className="portrait-edition">{edition || g.variant}</span>}
  </span>
}

function skillTraits(s: GeneralSkill) {
  const flags = (s.tags || '').split(', ')
  const traits:string[] = []
  if (flags.includes('Lord')) traits.push('主公')
  if (flags.includes('Awakening')) traits.push('觉醒')
  else if (flags.includes('Limited')) traits.push('限定')
  else if (flags.includes('Locked')) traits.push('锁定')
  if (flags.includes('Conversion')) traits.push('转换')
  if (s.actionForms === 'Active') traits.push('主动')
  if (s.executionForms?.includes('Trigger') && !traits.length) traits.push('触发')
  return traits
}

// Some editions already print the grant text in the parent skill. Move only
// complete, labelled notes into the subrows. Leave other conditions intact.
function skillCopy(skill: GeneralSkill) {
  const grants = skill.relatedSkills ?? []
  let main = skill.description
  const marker = '获得技能'
  const start = main.lastIndexOf(marker)
  if (grants.length && start >= 0 && main.endsWith('）。')) {
    const prefix = main.slice(0,start + marker.length)
    const notes = main.slice(prefix.length,-2).split('）和')
    if (notes.length === grants.length && grants.every((g,i) => notes[i].startsWith(g.name+'（'))) {
      return {
        main: prefix + grants.map(g => '“'+g.name+'”').join('和') + '。',
        related: grants.map((g,i) => ({ ...g, description:notes[i].slice(g.name.length+1) })),
      }
    }
  }
  const related = []
  for (const g of grants) {
    if (!g.description || g.description === skill.description) continue
    const label = ['【'+g.name+'】：','【'+g.name+'】',g.name+'：','\n']
      .find(tag => main.endsWith(tag+g.description))
    if (label) main = main.slice(0,-(label.length+g.description.length)).trimEnd()
    if (!main.includes(g.description)) related.push(g)
  }
  return { main, related }
}

const tactics:Record<string,string> = {
  'boundary:xu-sheng':'出杀时先扣住对手的防具或手牌。结算伤害前，比一比双方的手牌数和装备数，两项都占优或持平就能多造成一点伤害。',
  'classic:sun-ce':'红色的杀与决斗能带来额外手牌。留意准备阶段的体力，觉醒后可借英姿和英魂争取牌差。',
  'boundary:guan-xing-zhang-bao':'留好两张能配合的手牌，借父魂打开攻势。出牌阶段命中后，可在本回合继续利用武圣和咆哮。',
}

function CharacterRecord({ hero, entries, title }: {hero:Entry; entries:Entry[]; title:string}) {
  const [records, setRecords] = useState<HistoryEntry[]>()
  useEffect(() => {
    let active = true
    void readHistory(true).then(({list}) => { if (active) setRecords(list) })
    return () => { active = false }
  }, [])
  const history = (records ?? []).filter(r => r.summary.players.some(p =>
    p.isHuman && (p.generalName === hero.name || p.secondaryGeneralName === hero.name)))
  const variants = hero.characterId ? entries.filter(g => g.characterId === hero.characterId && g.id !== hero.id) : []
  return <div className="character-record">
    <h3>{hero.name} · {title}</h3>
    {hero.difference && <p>{hero.difference}</p>}
    <p>{factions[factionOf(hero)]}势力　初始体力 {hero.initialHp ?? hero.baseHp}　体力上限 {hero.baseHp}</p>
    <p>武将技　{hero.skills.map(skill => skill.name).join('、') || '无'}</p>
    <h3>本机出战记录</h3>
    {!records ? <p>正在读取战绩</p> : !history.length ? <p>还没有使用{hero.name}完成过对局。</p> :
      <><p>出战 {history.length} 局　获胜 {history.filter(r => r.outcome === 'Win').length} 局</p>
        {history.slice(0,5).map(r => <p key={r.id}>
          {new Date(r.recordedAtUtc).toLocaleDateString()}　{r.mode}　{r.summary.turnCount} 回合　
          {{Win:'胜',Loss:'负',Draw:'平'}[r.outcome]}
        </p>)}</>}
    {variants.length>0 && <><h3>相关版本</h3>{variants.map(g =>
      <p key={g.id}>{g.name}　{g.skills.map(s => s.name).join('、')}</p>)}</>}
  </div>
}

export function GeneralDetails({ general:g, profile, title, entries, close, previous, next, openVoices, onVoiceOpen }: {
  general:Entry; profile:Profile; title:string; entries:Entry[]; close:()=>void; previous?:()=>void; next?:()=>void
  openVoices:boolean; onVoiceOpen:()=>void
}) {
  const {prefs,update} = profile
  const {list,key,saved} = skinChoice(g.id,prefs.skins,g.portraitKey)
  const [index,set] = useState(saved)
  const [tab,show] = useState('技能')
  const [book,openBook] = useState(false)
  useEffect(() => {
    if (openVoices) { openBook(true); onVoiceOpen() }
  }, [openVoices,onVoiceOpen])
  const [voices,setVoices] = useState<Voice[]|null>(null)
  const selection = list[index] ?? list[0]
  const { playing, error, toggle, stop } = useAudition(prefs)
  const lastPlayed = useRef('')
  useEffect(() => {
    let active = true
    void allVoices().then(rows => { if (active) setVoices(voicesForGeneral(rows,g.id)) })
    return () => { active = false }
  },[g.id])
  const traits = [...new Set(g.skills.flatMap(skillTraits))]
  const summary = tactics[g.id] || g.difference
  const step = (n:number) => { stop(); set((n+list.length)%list.length) }
  const preview = (lines:Voice[]) => {
    if (playing && lines.includes(playing)) return stop()
    const current = lines.filter(v => !!v.skinId && v.skinId === selection?.id)
    const pool = current.length ? current : lines
    const voice = pool[(pool.findIndex(v => v.id === lastPlayed.current) + 1) % pool.length]
    lastPlayed.current = voice.id
    toggle(voice)
  }
  const seal = (skill:Pick<GeneralSkill,'id'|'name'|'contentId'>,className:string) => {
    const clips = (voices ?? []).filter(v => v.role === 'skill' && v.skillName === skill.name &&
      (!v.skillId || v.skillId === (skill.contentId ?? skill.id)))
    if (!clips.length) return <span className={className}><b>{skill.name}</b></span>
    return <button aria-label={'试听'+skill.name} className={className} onClick={() => preview(clips)}>
      <b>{skill.name}</b>{playing && clips.includes(playing) ? <Square fill="currentColor"/> : <Volume2/>}
    </button>
  }
  return <Modal title="武将信息" size="archive-dialog gallery-details" close={close} quickSettings={book ? undefined : profile}>
    <div className="library">
      <div className="showcase">
        <img src={selection?.url ?? portrait(g.id, prefs.skins, g.portraitKey)} alt={g.name}/>
        <PortraitMarks general={g}/>
        {list.length > 1 && <div className="skin-stepper">
          <button aria-label="上一张皮肤" onClick={() => step(index-1)}><ChevronLeft/></button>
          <span>{selection?.name.split('*')[0] ?? '经典形象'} <small>{index+1} / {list.length}</small></span>
          <button aria-label="下一张皮肤" onClick={() => step(index+1)}><ChevronRight/></button>
        </div>}
        {(playing || error) && <p className="voice-bubble" role="status">{error || playing?.lineText || playing?.skillName}</p>}
      </div>
      <section className="general-copy">
        <nav className="archive-tabs" aria-label="武将信息分类">
          {['技能','列传','皮肤'].map(name => <button key={name} aria-pressed={tab === name}
            onClick={() => { stop(); show(name) }}>{name}</button>)}
        </nav>
        <div className="general-info">
          {tab === '技能' && <section className="general-summary">
            <div className="general-identity">
              <span>{title}</span>
              <h2>{g.name}</h2>
              <small>{factions[factionOf(g)]}　体力 {g.initialHp ?? g.baseHp} / {g.baseHp}</small>
            </div>
            <div className="general-highlights">
              <h3>{summary ? '武将特点' : '武将技'}{g.playable === false && <small>仅展示</small>}</h3>
              <p>{summary || g.skills.map(s => s.name).join(' · ') || '无武将技'}</p>
              <div>{traits.map(t => <span key={t}>{t}</span>)}</div>
            </div>
          </section>}
          <div className="general-reading" key={tab}>
            {tab === '技能' && g.skills.map(s => {
              const { main, related } = skillCopy(s)
              const tags = skillTraits(s)
              return <article key={s.id || s.name} className="general-skill">
                {seal(s,'skill-seal')}
                <div className="skill-description">
                  <p>{tags.length>0 && <em title={tags.join('、')}>{tags[0][0]}</em>}{main}</p>
                  {related.map(derived => <section className="derived-skill" key={derived.id}>
                    {seal(derived,'derived-title')}<p>{derived.description}</p>
                  </section>)}
                </div>
              </article>
            })}
            {tab === '列传' && <CharacterRecord hero={g} title={title} entries={entries}/>}
            {tab === '皮肤' && (list.length ? <div className="skin-rail">{list.map((s,n) =>
              <button key={s.id} aria-pressed={n===index} onClick={() => step(n)} title={s.name}>
                <img loading="lazy" src={s.url} alt=""/><span>{s.name.split('*')[0]}</span>
                {saved===n && <small>使用中</small>}</button>)}</div> : <p>当前武将只有默认立绘。</p>)}
          </div>
          <footer className="general-tools">
            <button aria-label="台词" onClick={() => { stop(); openBook(true) }}><MessageSquareText/>台词</button>
            {(tab === '皮肤' || index!==saved) && <button className="archive-red" disabled={index===saved || !selection}
              onClick={() => update({skins:{...prefs.skins,[key]:selection.id,[g.id]:selection.id}})}>
              {index===saved ? <><Check size={16}/>已使用</> : '使用此皮肤'}</button>}
            <div>
              <button aria-label="上一位武将" onClick={previous} disabled={!previous}><ChevronLeft/></button>
              <button aria-label="下一位武将" onClick={next} disabled={!next}><ChevronRight/></button>
            </div>
          </footer>
        </div>
      </section>
    </div>
    {book && <VoiceBook general={g.id} skin={list[saved]?.id} voices={voices} profile={profile} close={() => openBook(false)}/>}
  </Modal>
}
