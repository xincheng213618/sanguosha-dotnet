import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Check, FolderOpen, Maximize, Minimize, Settings2, Trash2, Upload, X } from 'lucide-react'
import { desktopSettings, operationDefaults, type Profile } from './preferences'
import { localTrack, sceneMusic, setLocalTrack, type AudioScene } from './localAudio'
import { AudioMenu } from './AudioMenu'
import './audio.css'

export function Modal({ title, close, children, size = '', quickSettings }: {
  title: string; close: () => void; children: ReactNode; size?: string; quickSettings?: Profile
}) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const d = ref.current!
    d.showModal()
    return () => d.close()
  }, [])
  return <dialog ref={ref} className={'modal ' + size} aria-label={title}
    onCancel={event => { event.preventDefault(); event.stopPropagation(); close() }}
    onClick={event => { if (event.target === ref.current) close() }}>
    <div className="panel">
      <header className="bar">
        <h2>{title}</h2>
        <button type="button" aria-label="关闭" className="icon" onClick={close}><X /></button>
        {quickSettings && <div className="archive-controls">
          <AudioMenu profile={quickSettings}/><Settings profile={quickSettings}/>
        </div>}
      </header>
      <div className="modal-body">{children}</div>
    </div>
  </dialog>
}

function useWindowMode() {
  const [full, setFull] = useState(!!document.fullscreenElement)
  useEffect(() => {
    const update = () => setFull(!!document.fullscreenElement)
    document.addEventListener('fullscreenchange', update)
    return () => document.removeEventListener('fullscreenchange', update)
  }, [])
  const toggle = () => (full ? document.exitFullscreen() : document.documentElement.requestFullscreen()).catch(() => {})
  return {full,toggle}
}

export function Fullscreen() {
  const {full,toggle} = useWindowMode()
  if (!document.fullscreenEnabled) return null
  return <button className="icon" aria-label={full ? '退出全屏' : '全屏'} title={full ? '退出全屏' : '全屏'} onClick={toggle}>
    {full ? <Minimize/> : <Maximize/>}
  </button>
}

function Toggle({ name, value, onChange, hint }: {
  name: string; value: boolean; onChange: (checked: boolean) => void; hint?: string
}) {
  return <button type="button" role="switch" aria-checked={value} aria-label={name} className="settings-toggle"
    onClick={() => onChange(!value)}>
    <span className="archive-check">{value && <Check size={17}/>}</span>
    <span>{name}{hint && <small>{hint}</small>}</span>
  </button>
}

function Track({ scene, name, profile }: { scene: AudioScene; name: string; profile:Profile }) {
  const [file, setName] = useState('')
  const [original, setOriginal] = useState('')
  const [busy, wait] = useState(true)
  const [error, fail] = useState('')
  useEffect(() => {
    const cancel = new AbortController()
    void sceneMusic().then(tracks => {
      if (!cancel.signal.aborted) setOriginal(tracks[scene] ?? '')
    })
    void localTrack(scene).then(current => {
      if (!cancel.signal.aborted) setName(current?.name ?? '')
    }).catch(() => fail('浏览器未开放本地音频存储。')).finally(() => wait(false))
    return () => cancel.abort()
  }, [scene])
  const change = async (next: File | null) => {
    wait(true)
    fail('')
    try {
      await setLocalTrack(scene, next)
      if (scene === 'battle') profile.update({battleTrack:'local'})
      setName(next?.name ?? '')
    } catch (e) { fail(e instanceof Error ? e.message : '音频无法使用。') }
    finally { wait(false) }
  }
  const defaultTrack = scene === 'battle' && profile.prefs.battleTrack === 'default'
  const selected = !defaultTrack && file
  return <div className="track-picker">
    <div><b>{name}</b><small title={selected || original}>{busy ? '正在读取…' :
      selected || (original ? '默认曲目 · 本机曲库' : '未选择')}</small></div>
    {scene === 'battle' && file && (original || defaultTrack) &&
      <button className="archive-link" disabled={busy} title={defaultTrack ? file : original}
        onClick={()=>profile.update({battleTrack:defaultTrack?'local':'default'})}>
        {defaultTrack ? '用自选' : '用默认'}
      </button>}
    <label title={'选择' + name} className="icon"><FolderOpen/>
      <input type="file" aria-label={'选择' + name} accept="audio/*" disabled={busy}
        onChange={event => {
          const selected = event.target.files?.[0]
          event.target.value = ''
          if (selected) void change(selected)
        }}/>
    </label>
    {file && <button className="icon" aria-label={'移除' + name} title={original ? '移除自选文件，恢复默认曲目' : '移除自选文件'}
      disabled={busy} onClick={() => change(null)}><Trash2/></button>}
    {error && <small role="alert">{error}</small>}
  </div>
}

const volumes = [
  ['总音量','volume'], ['背景音乐','musicVolume'], ['武将配音','voiceVolume'],
  ['卡牌声音','cardVolume'], ['其他音效','effectVolume'],
] as const

function Basics({profile}: {profile:Profile}) {
  const {prefs,update} = profile
  const {full,toggle} = useWindowMode()
  return <>
    {document.fullscreenEnabled && <label className="window-mode">游戏窗口
      <select value={full?'full':'window'} onChange={toggle}>
        <option value="window">窗口模式</option>
        <option value="full">全屏模式</option>
      </select>
    </label>}
    <div className="settings-switches">
      <Toggle name="战斗特效" value={prefs.effects} onChange={effects=>update({effects})}/>
      <Toggle name="战斗音效" value={prefs.sounds} onChange={sounds=>update({sounds})}/>
      <Toggle name="背景音乐" value={prefs.music} onChange={music=>update({music})}/>
      <Toggle name="武将配音" value={prefs.voices} onChange={voices=>update({voices})}/>
    </div>
    <div className="settings-levels">
      {volumes.map(([name,key])=>{
        const percent = Math.round(prefs[key]*100)
        return <label key={key} className="volume-picker">
          <span>{name}</span>
          <input type="range" aria-label={name} min={0} max={100} step={1} value={percent} aria-valuetext={percent+'%'}
            onChange={event => update({[key]:Number(event.target.value)/100})}/>
          <b>{percent}%</b>
        </label>
      })}
    </div>
    <div className="audio-tracks">
      <Track scene="lobby" name="大厅音乐" profile={profile}/>
      <Track scene="battle" name="对局音乐" profile={profile}/>
      <small>自选音乐仅保存在此浏览器，移除后恢复本机可用的默认曲目。</small>
    </div>
  </>
}

function TableSettings({prefs,update}:Profile) {
  return <div className="settings-options">
    <Toggle name="自动选择目标" value={prefs.autoTarget} onChange={autoTarget=>update({autoTarget})}
      hint="出牌时只有一名合法目标，先选中该角色，仍需确认。"/>
    <Toggle name="智能选牌" value={prefs.smartResponse} onChange={smartResponse=>update({smartResponse})}
      hint="需要打出【杀】或【闪】时，预选唯一可用的手牌。转换技和装备仍需手动发动。"/>
    <Toggle name="双击快速确认" value={prefs.doubleClickConfirm} onChange={doubleClickConfirm=>update({doubleClickConfirm})}
      hint="出牌或响应时，双击已满足条件的手牌或目标即可确认。"/>
    <Toggle name="技能详细提示" value={prefs.showSkillHints} onChange={showSkillHints=>update({showSkillHints})}
      hint="鼠标停在自己的技能按钮上时，显示技能说明。"/>
    <button className="archive-link" onClick={()=>update(operationDefaults)}>恢复牌局默认设置</button>
  </div>
}

const shortcuts = [
  ['Ctrl + M','开启或关闭全部游戏声音'], ['1 – 9','按手牌顺序选牌'], ['Shift + ← / →','移动聚焦的手牌'],
  ['Enter','确认当前选择'], ['Esc','取消选择或关闭窗口'], ['Ctrl + Enter','结束出牌'],
  ['L','查看牌局记录'], ['F1','查看游戏规则'],
]

function OtherSettings({prefs,update}:Profile) {
  return <>
    <Toggle name="同一武将的技能配音不重叠" value={prefs.avoidVoiceOverlap}
      onChange={avoidVoiceOverlap=>update({avoidVoiceOverlap})}/>
    <section className="settings-keys" aria-label="牌局快捷键">
      <h3>牌局快捷键</h3>
      {shortcuts.map(([keys,name])=><div key={keys}><kbd>{keys}</kbd>{name}</div>)}
    </section>
  </>
}

function SettingsPanel({ profile, close }: { profile: Profile; close: () => void }) {
  const { update, unsaved } = profile
  const [tab, select] = useState('基础')
  const [status, report] = useState('')
  const [error, fail] = useState('')
  const [pending, set] = useState<Awaited<ReturnType<typeof desktopSettings>>>()
  const preview = async (file: File) => {
    report('')
    fail('')
    try { set(await desktopSettings(file)) }
    catch (e) { fail(e instanceof Error ? e.message : '导入设置失败。') }
  }
  return <Modal title="游戏设置" close={close} size="archive-dialog audio-settings">
    <nav className="archive-tabs" aria-label="设置分类">
      {['基础','牌局','其他'].map(name=><button key={name} aria-pressed={name===tab} onClick={()=>select(name)}>{name}</button>)}
    </nav>
    <section className="settings-page" aria-label={tab+'设置'} key={tab}>
      {tab === '基础' ? <Basics profile={profile}/> : tab === '牌局' ? <TableSettings {...profile}/> : <OtherSettings {...profile}/>}
    </section>
    <footer className="settings-import">
      <label className="archive-link"><Upload size={16}/>导入桌面版设置
        <input type="file" aria-label="导入桌面版设置" accept=".json,application/json" onChange={event => {
          const file = event.target.files?.[0]
          event.target.value = ''
          if (file) void preview(file)
        }}/>
      </label>
      {error ? <p role="alert">{error}</p> : <small role={status || unsaved ? 'status' : undefined}>
        {unsaved ? '无法写入，设置仅本次有效。' : status || '设置自动保存在此浏览器。'}
      </small>}
      <button className="archive-red" onClick={close}>完成</button>
    </footer>
    {pending && <Modal title="导入桌面版设置" size="archive-dialog settings-preview" close={() => set(undefined)}>
      <p>将替换当前的音量、声音开关、动画和皮肤偏好。保留本地音乐文件、昵称与头像。</p>
      <div className="settings-summary">
        <p>游戏声音　{pending.changes.sounds ? '开' : '关'}　·　音量 {Math.round(pending.changes.volume * 100)}%</p>
        <p>战斗特效　{pending.changes.effects ? '开' : '关'}</p>
        <p>武将配音　{pending.changes.voices ? '开' : '关'}</p>
        <p>背景音乐　{pending.changes.music ? '开' : '关'}</p>
        <p>匹配皮肤　{Object.keys(pending.changes.skins).length} 项
          {!!pending.ignored && '　·　跳过未收录的 ' + pending.ignored + ' 项'}</p>
      </div>
      <button className="archive-red" onClick={() => {
        update(pending.changes)
        set(undefined)
        report('已导入桌面版设置。')
      }}>确认导入</button>
    </Modal>}
  </Modal>
}

export function Settings({ profile }: { profile: Profile }) {
  const [open, setOpen] = useState(false)
  return <>
    <button type="button" className="icon" aria-label="设置" title="设置" onClick={() => setOpen(true)}><Settings2 /></button>
    {open && <SettingsPanel profile={profile} close={() => setOpen(false)}/>}
  </>
}

export function ModePicker({ profile }: { profile: Profile }) {
  const { prefs, update } = profile
  return <div className="modes">
    <div className="segments" aria-label="人数">{([8, 5] as const).map(n =>
      <button key={n} aria-pressed={n === prefs.count} onClick={() => update({ count: n })}>{n === 8 ? '八人身份' : '五人身份'}</button>)}
    </div>
    <div className="segments" aria-label="牌堆">
      <button aria-pressed={prefs.military} onClick={() => update({ military: true })} title="军争 160 张">军争</button>
      <button aria-pressed={!prefs.military} onClick={() => update({ military: false })} title="标准 108 张">标准</button>
    </div>
  </div>
}

export function ErrorNote({ text, dismiss }: { text: string; dismiss: () => void }) {
  if (!text) return null
  return <div role="alert" className="notice">{text}<button className="icon" aria-label="关闭提示" onClick={dismiss}><X size={18} /></button></div>
}
