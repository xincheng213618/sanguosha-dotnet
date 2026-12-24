import { useEffect, useRef, useState } from 'react'
import { Download, History, Upload } from 'lucide-react'
import { Modal } from './Controls'
import { parseHistory, readHistory, rememberMatch, saveJson, type HistoryEntry } from './history'
import './history.css'

function hero(entry: HistoryEntry) { return entry.summary.players.find(p => p.isHuman)! }
function label(entry: HistoryEntry) {
  const human = hero(entry)
  if (human.teamRank) return '同船第' + human.teamRank + '名'
  if (human.survivalRank) return '第' + human.survivalRank + '名'
  return { Win:'胜利', Loss:'败北', Draw:'平局' }[entry.outcome]
}

export function MatchStats({ entry }: {entry: HistoryEntry}) {
  const { players, turnCount, dragonBoatRounds, dragonBoatTeams } = entry.summary
  const teams: Record<string,string> = { 'team:wei':'魏船','team:shu':'蜀船','team:wu':'吴船','team:qun':'群船' }
  return <section className="match-stats">
    <div className="bar"><span>{entry.mode}</span><small>{players.length} 人 · {dragonBoatRounds && dragonBoatRounds + ' 轮 · '}{turnCount} 个行动回合</small></div>
    {dragonBoatTeams && <p>{[...dragonBoatTeams].sort((a,b) => a.rank-b.rank).map(t =>
      teams[t.teamId] + ' ' + t.treasures + '/12' + (t.tangZiVictory ? '（唐咨）' : '')).join('　')}</p>}
    <div className="stats-scroll"><table><thead><tr>
      {['武将',entry.summary.isSurvival ? '名次' : '阵营','状态','用牌','响应','伤害','承伤','回复','救援','击败'].map(h => <th key={h}>{h}</th>)}
    </tr></thead>
    <tbody>{players.map(p => <tr key={p.seat} className={p.isHuman?'mine':''}>
      <td><small>{String(p.displaySeatNumber ?? p.seat + 1).padStart(2,'0')}</small> {p.generalName}
        {p.secondaryGeneralName && ' / ' + p.secondaryGeneralName}{p.isHuman ? ' · 你' : ''}</td>
      <td>{p.survivalRank ? '第' + p.survivalRank + '名' : p.camp}{p.teamRank && ' · ' + p.teamRank}</td>
      <td>{p.isResting ? '休整' : p.isAlive ? '存活' : '阵亡'}</td>
      {[p.cardsUsed,p.responses,p.damageDealt,p.damageTaken,p.recovery,p.rescueCards,p.defeats].map((v,i) => <td key={i}>{v}</td>)}
    </tr>)}</tbody></table></div>
  </section>
}

export function HistoryPanel({ close }: { close: () => void }) {
  const [matches, setMatches] = useState<HistoryEntry[]>([])
  const [selected, select] = useState('')
  const [message, setMessage] = useState('')
  const [temporary, setTemporary] = useState(false)
  const [busy, setBusy] = useState(true)
  const file = useRef<HTMLInputElement>(null)
  const current = matches.find(e => e.id === selected) ?? matches[0]
  async function load() {
    const { list, temporary } = await readHistory()
    setMatches(list)
    setTemporary(temporary)
    setBusy(false)
  }
  useEffect(() => { void load() }, [])
  async function importFiles(files: File[]) {
    setBusy(true)
    let added = 0, skipped = 0
    for (const file of files) {
      if (file.size > 32 * 1024 * 1024) { skipped++; continue }
      try {
        const value = JSON.parse(await file.text())
        for (const entry of Array.isArray(value) ? value : [value]) {
          const match = parseHistory(entry)
          if (match && await rememberMatch(match)) added++
          else skipped++
        }
      } catch { skipped++ }
    }
    setMessage('已导入 ' + added + ' 局' + (skipped ? '，跳过重复、过大或无效记录 ' + skipped + ' 条' : ''))
    await load()
  }
  return <Modal title="对局战绩" size="history-panel" close={close}>
    <div className="bar history-tools">
      <span>本机最近 {matches.length} 局 · 胜 {matches.filter(e => e.outcome === 'Win').length} 局</span>
      <div className="row">
        <input ref={file} hidden type="file" accept=".json" multiple onChange={e => {
          void importFiles(Array.from(e.target.files ?? [])); e.target.value = ''
        }}/>
        <button className="secondary" disabled={busy} onClick={() => file.current?.click()}><Upload size={16}/>导入战绩</button>
        <button className="secondary" disabled={busy || !matches.length} onClick={async () => saveJson('card-history.json',(await readHistory(true)).list)}><Download size={16}/>导出全部</button>
      </div>
    </div>
    {temporary && <p className="problem">浏览器存储不可用，部分战绩只能在当前页面查看，请及时导出。</p>}
    {message && <p role="status">{message}</p>}
    {current ? <div className="history-content">
      <div className="history-list">{matches.map(e => <button key={e.id} aria-pressed={e.id === current.id} onClick={() => select(e.id)}>
        <span>{hero(e).generalName} · {hero(e).camp}<small>{new Date(e.recordedAtUtc).toLocaleString('zh-CN',{dateStyle:'short',timeStyle:'short'})}</small></span>
        <b data-outcome={e.outcome}>{label(e)}</b></button>)}</div>
      <MatchStats entry={current}/>
    </div> : <div className="empty"><History/>{busy?'正在读取战绩':'还没有战绩，完成一局后会自动记录'}</div>}
    <small>可导入旧版 CardGame / History 中的 JSON 文件。战绩只包含终局统计，保存在当前浏览器。</small>
  </Modal>
}
