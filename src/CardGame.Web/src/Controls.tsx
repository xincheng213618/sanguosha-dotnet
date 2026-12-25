import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Check, FolderOpen, Maximize, Minimize, Settings2, Trash2, Upload, X } from 'lucide-react'
import { desktopSettings, type Profile } from './preferences'
import { localTrack, sceneMusic, setLocalTrack, type AudioScene } from './localAudio'
import './audio.css'

export function Modal({ title, close, children, size = '' }: {
  title: string; close: () => void; children: ReactNode; size?: string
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
      <header className="bar"><h2>{title}</h2><button type="button" aria-label="关闭" className="icon" onClick={close}><X /></button></header>
      <div className="modal-body">{children}</div>
    </div>
  </dialog>
}

export function Fullscreen() {
  const [full, setFull] = useState(!!document.fullscreenElement)
  useEffect(() => {
    const update = () => setFull(!!document.fullscreenElement)
    document.addEventListener('fullscreenchange', update)
    return () => document.removeEventListener('fullscreenchange', update)
  }, [])
  if (!document.fullscreenEnabled) return null
  const toggle = () => (full ? document.exitFullscreen() : document.documentElement.requestFullscreen()).catch(() => {})
  return <button className="icon" aria-label={full ? '退出全屏' : '全屏'} title={full ? '退出全屏' : '全屏'} onClick={toggle}>
    {full ? <Minimize/> : <Maximize/>}
  </button>
}

function Toggle({ name, value, onChange, hint }: {
  name: string; value: boolean; onChange: (checked: boolean) => void; hint?: string
}) {
  return <div className="setting"><div>{name}{hint && <small>{hint}</small>}</div>
    <button role="switch" aria-checked={value} aria-label={name} className="switch"
      onClick={() => onChange(!value)}><span>{value && <Check size={14}/>}</span></button>
  </div>
}

function Track({ scene, name }: { scene: AudioScene; name: string }) {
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
      setName(next?.name ?? '')
    } catch (e) { fail(e instanceof Error ? e.message : '音频无法使用。') }
    finally { wait(false) }
  }
  return <div className="track-picker">
    <div><b>{name}</b><small title={file || original}>{busy ? '正在读取…' :
      file || (original ? '默认曲目 · 本机曲库' : '未选择')}</small></div>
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

function SettingsPanel({ profile, close }: { profile: Profile; close: () => void }) {
  const { prefs, update, unsaved } = profile
  const [status, report] = useState('')
  const [error, fail] = useState('')
  const [pending, set] = useState<Awaited<ReturnType<typeof desktopSettings>>>()
  const preview = async (file: File) => {
    report('')
    fail('')
    try { set(await desktopSettings(file)) }
    catch (e) { fail(e instanceof Error ? e.message : '导入设置失败。') }
  }
  return <Modal title="游戏设置" close={close} size="audio-settings">
    <Toggle name="战斗特效" hint="开关对局动画，设置保存在本机" value={prefs.effects} onChange={effects => update({ effects })}/>
    <hr/>
    <Toggle name="战斗音效" hint="控制全部游戏声音　Ctrl + M" value={prefs.sounds} onChange={sounds => update({ sounds })}/>
    <label className="setting volume-picker"><span>总音量</span>
      <input type="range" aria-label="总音量" min={0} max={100} step={1} value={Math.round(prefs.volume * 100)}
        onChange={event => update({ volume: Number(event.target.value) / 100 })}/>
      <b>{Math.round(prefs.volume * 100)}%</b>
    </label>
    <div className="audio-switches">
      <Toggle name="武将配音" value={prefs.voices} onChange={voices => update({ voices })}/>
      <Toggle name="背景音乐" value={prefs.music} onChange={music => update({ music })}/>
    </div>
    <div className="audio-tracks">
      <Track scene="lobby" name="大厅音乐"/>
      <Track scene="battle" name="对局音乐"/>
      <small>优先播放你选择的文件，仅保存在此浏览器。移除后恢复本机可用的默认曲目。</small>
    </div>
    <div className="settings-import">
      <label><Upload size={16}/>导入桌面版设置
        <input type="file" aria-label="导入桌面版设置" accept=".json,application/json" onChange={event => {
          const file = event.target.files?.[0]
          event.target.value = ''
          if (file) void preview(file)
        }}/>
      </label>
      <small>{unsaved ? '无法写入，设置仅本次有效。' : '设置自动保存在此浏览器。'}</small>
    </div>
    {status && <p className="muted" role="status">{status}</p>}
    {error && <p role="alert">{error}</p>}
    <button className="primary wide" onClick={close}>完成</button>
    {pending && <Modal title="导入桌面版设置" close={() => set(undefined)}>
      <p>将替换当前的音量、声音开关、动画和皮肤偏好。保留本地音乐文件、昵称与头像。</p>
      <div className="settings-summary">
        <p>游戏声音　{pending.changes.sounds ? '开' : '关'}　·　音量 {Math.round(pending.changes.volume * 100)}%</p>
        <p>战斗特效　{pending.changes.effects ? '开' : '关'}</p>
        <p>武将配音　{pending.changes.voices ? '开' : '关'}</p>
        <p>背景音乐　{pending.changes.music ? '开' : '关'}</p>
        <p>匹配皮肤　{Object.keys(pending.changes.skins).length} 项
          {!!pending.ignored && '　·　跳过未收录的 ' + pending.ignored + ' 项'}</p>
      </div>
      <button className="primary wide" onClick={() => {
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
