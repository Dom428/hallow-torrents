# Hallow Torrents - the pipe contract for Hallow Remote (and Hallow Browser)

Hallow Torrents 1.4 answers everything a phone page needs over the family pipe. A later Hallow Remote update can add a **Torrents** tab by proxying these commands - Remote itself doesn't change in 1.4.

## Transport

- Pipe `\\.\pipe\HallowFamily.Torrents.<Windows user name>` - one UTF-8 line in, one line out (`\n`), then the pipe closes. Only the same Windows user on the same PC can open it (no network access).
- Or `HallowTorrents.exe --cmd "<line>"` from a script: prints the answer, exit code `0` = `ok`, `1` = `error`, `2` = Hallow Torrents isn't running.
- Answers start with `ok` (maybe followed by a space and JSON) or `error <message for people>`.
- The same commands work against the windowed app and the headless copy (`HallowTorrentsHeadless.exe` / `HallowTorrents.exe --headless`).
- Field names are stable from 1.4 on; new fields may be added later, so ignore ones you don't know. Speeds are bytes per second, sizes bytes, times seconds, `progress` is 0..1.

## The VPN lock (never relaxed by anything here)

Torrents only ever run over the VPN. A torrent added or resumed from a phone **waits for the VPN** like any other: `vpnLocked: true` and `status: "waiting-vpn"` until it's connected. Remote should show that plainly and offer Hallow VPN's own `connect fastest` (Remote already talks to Hallow VPN) - Hallow Torrents' pipe doesn't connect the VPN for you; the web interface's "Connect VPN" button does the same `connect fastest` call.

## Commands

| Command | Answer |
|---|---|
| `ping` | `ok {"app":"Torrents","version":"1.4"}` (the headless copy adds `"headless":true`) |
| `status` | `ok {...}` counts and speeds only - no names, hashes or addresses (also in `%APPDATA%\HallowTorrents\status.json`). 1.4 adds `webUi` and `headless`. |
| `list` | `ok {list}` - see below |
| `stats` | `ok {stats}` - see below |
| `add <magnet> [--category <name>] [--direct]` | `ok {"id":"<hash>","asking":false,"category":"Movies"}`. **Use `--direct` from a phone**: it adds straight away. Without it the app may open its Add window on the PC (`"asking":true`, `"id"` missing) - that's for Hallow Browser on the same PC. Only `magnet:` links and existing `.torrent` paths are accepted; `--category` must be one of your categories (case doesn't matter; the answer has its real name). Errors: `error only magnet links and .torrent files can be added`, `error no category called X (Movies, TV, ...)`, `error That torrent is already in the list.` |
| `pause <hash>` / `resume <hash>` | `ok {"hash":"<full hash>","paused":true,"vpnLocked":false}`. `<hash>` = the info hash from `list`, or a unique start of it (8+ hex characters). Errors: `error no torrent with that hash`, `error give the torrent's info hash (from list)`, `error more than one torrent starts with that - give more of the hash` |
| `pause-all` / `resume-all` | `ok` |
| `search <words> [--n 10] [--cat movies\|tv\|music\|games\|software\|books\|other]` | `ok {search}` - see below. `show s01e02` searches that episode, `tt0111161` a movie by IMDb id. Can take up to ~20 s (each indexer has a 15 s timeout): use a 45 s pipe timeout. `error waiting for the VPN - searches only go out over it (nothing was sent)` while locked and no local indexer manager is set up. |
| `search-add <id> [--category <name>]` | the same answer as `add`. `<id>` comes from the last `search` (ids live until the next search). **1.8:** add `--client <id>` to both `search` and `search-add` so other callers can't replace your ids - see "Categories and per-client search ids (1.8)" below. |
| `menu` / `invoke <id>` | Hallow Hub's generic tray menu (`pause-all`, `resume-all`, `add-magnet`, `connect-vpn`, `settings`; 1.9 adds `switch-p2p`) |
| `open [transfers\|search\|rss\|stats\|apps\|settings]` | opens the window on the PC (`error` on the headless copy) - not for phones |

### `list`

```json
{
  "vpnLocked": false,
  "held": null,
  "game": null,
  "downBps": 524288,
  "upBps": 81920,
  "count": 1,
  "torrents": [
    {
      "hash": "0123456789abcdef0123456789abcdef01234567",
      "name": "Made.Up.Movie.2024.1080p.WEB-DL",
      "progress": 0.4213,
      "downBps": 524288,
      "upBps": 81920,
      "state": "Downloading",
      "status": "downloading",
      "category": "Movies",
      "size": 2147483648,
      "done": 904726528,
      "eta": 2369,
      "seeds": 12,
      "peers": 3,
      "ratio": 0.09,
      "paused": false,
      "complete": false,
      "flagged": false,
      "vpnLocked": false
    }
  ]
}
```

- `held`: `null`, `"vpn"` (the VPN is off - nothing runs) or `"game"` (paused while a game runs; `game` has its name).
- `state` is Hallow's own wording (show it as is): `Downloading`, `Seeding`, `Waiting for VPN`, `Paused`, `Paused for game`, `Queued`, `Getting info`, `Checking`, `Starting`, `Done`, `Done (limit reached)`, `Error`.
- `status` is a stable code for colours / icons: `downloading`, `seeding`, `waiting-vpn`, `paused`, `game`, `queued`, `metadata`, `checking`, `starting`, `done`, `error`.
- `eta` is `null` when unknown or finished. `flagged`: Microsoft Defender found something or a file looks suspicious - show "Check before opening on the PC", never offer to open it.
- A torrent's `vpnLocked` is true while the engine is locked and it isn't paused by you (it will start when the VPN is back).
- Sorted: unfinished first in queue order, then finished ones.

### `stats`

```json
{
  "session": { "down": 904726528, "up": 81920000, "ratio": 0.091, "seedSecs": 3600, "lockedSecs": 120, "blocked": 0 },
  "allTime": { "down": 52613349376, "up": 61203283968, "ratio": 1.163, "seedSecs": 864000, "lockedSecs": 7200, "blocked": 14 },
  "since": "2026-11-21T22:13:05",
  "sessionStart": "2026-11-22T09:00:00",
  "downBps": 524288,
  "upBps": 81920,
  "torrents": 7,
  "downloading": 2,
  "seeding": 3,
  "vpnLocked": false,
  "blocklistRanges": 0
}
```

`lockedSecs` = time torrents waited because the VPN was off; `blocked` = peers the IP blocklist refused. Times are local time, `yyyy-MM-ddTHH:mm:ss`.

### `search`

```json
{
  "query": "night sky s01e01", "mode": "tv", "locked": false, "ms": 2140, "total": 9, "count": 2,
  "indexers": [
    { "name": "Home Prowlarr", "state": "ok", "count": 9, "ms": 640, "error": null, "local": true }
  ],
  "results": [
    {
      "id": "r1", "title": "Night.Sky.S01E01.1080p.WEB-DL.DDP5.1.H.264-NTb", "indexer": "Home Prowlarr",
      "size": 3040870400, "seeders": 812, "peers": 950, "score": 179.2,
      "resolution": "1080p", "source": "WEB-DL", "codec": "x264", "hdr": "", "audio": "DD+", "group": "NTb",
      "season": 1, "episode": 1, "category": "TV", "published": "2026-11-21T14:00:00",
      "flags": [], "notes": [], "magnet": null, "infoHash": "aa11...", "inList": false
    }
  ]
}
```

- Results are ranked best first; likely fakes are last with `flags` saying why - show those greyed out with the reason.
- `indexers[].state`: `ok`, `timeout`, `error` (with `error`), `locked` (waiting for the VPN). `local: true` = an indexer manager at a private address reached directly (1.4) - show "Local server - not through VPN (private address)".
- API keys never appear in any answer.

## The web interface (for comparison)

The 1.4 web interface (`http://<address>:<port>/ui/`, off by default) uses the same shapes: `GET /ui/api/list` = `list`, `GET /ui/api/stats` = `stats`, `POST /ui/api/search` (`q`, `cat`, `n`) = `search` plus `ok` / `error`. It needs the Web API sign-in and an `X-CSRF-Token` header on every POST - Remote should use the pipe, not the web interface.

## Speed test, leak drill, socket watchdog (1.5)

Check `ping`'s `version` >= 1.5 first. None of these answers carries a peer address, the VPN address or another torrent's name.

| Command | Answer |
|---|---|
| `speedtest` / `speedtest status` | `ok {"running":true,"state":"running","name":"...","progress":41.2,"bytes":...,"size":...,"avgMBps":36.8,"peakMBps":51.4,"avgMbit":308.7,"peakMbit":431.2,"seconds":...,"activeSeconds":...,"firstByteSeconds":3,"peersMax":61,"peersAvg":47,"cpuPct":1.6,"cpuPctOneCore":38,"profile":"balanced","started":"...","finished":null,"error":null,"source":"..."}` (`state`: `none`, `starting`, `waiting-vpn`, `held`, `running`, `done`, `stopped`, `error`) |
| `speedtest ubuntu` / `speedtest <magnet>` / `speedtest <path.torrent>` | starts one (Ubuntu's current desktop .torrent is fetched from releases.ubuntu.com over the VPN); `error ...` while the VPN is off or one runs. `--cmd` waits 90 s for it. |
| `speedtest stop` | `ok` (it pauses the torrent; the files stay in `<save folder>\Speed test`) |
| `leak-drill` | `ok started ...` or `error <why it can't run>` (VPN off, nothing downloading, the watchdog stopped torrents) - it disconnects Hallow VPN on purpose, so only offer it behind a clear confirmation |
| `leak-drill status` | `ok {"running":false,"state":"done","pass":true,"mode":"...","lockedMs":388,"socketsClosedMs":520,"resumedMs":7400,"samples":41,"socketsSeen":1312,"checks":[{"name":"...","pass":true,"detail":"..."}],"problems":0}` |
| `leak-drill --wait` | runs it and answers with the report (`ok {...}` on PASS, `error FAIL {...}`); `--cmd` waits 4 minutes |
| `watchdog` | `ok {"on":true,"everySeconds":3,"checks":1204,"lastSockets":31,"lastCheck":"...","alert":null,"alertAt":null,"locked":false}` - `alert` is a kind ("TCP socket on an address that isn't the VPN's"), never an address |
| `watchdog resume` | after a watchdog stop: `ok resumed` (torrents start again on the VPN); `ok nothing to resume` |

status.json (1.5) adds `perf` (`balanced` / `max` / `light` / `gaming`), `watchdog` (true), `watchdogLocked`, `speedTest`, `leakDrill` (running or not), `repairedPieces` (pieces the recheck on completion found bad on disk and downloaded again, this session).

## Send to Jellyfin (1.6)

`nas-status` -> `ok {"on":true,"destination":true,"queued":0,"copying":1,"waiting":0,"failed":0,"done":12,"jellyfin":true,"jellyfinKey":true,"refreshes":3,"lastRefresh":"..."}` - counts only (never file names, the NAS folder or the key). status.json has the same block as `nas`.

## Categories and per-client search ids (1.8)

Check `ping`'s `version` >= 1.8 first (older copies answer `error unknown command` to `categories`, and would treat `--client x` as search words - so don't send it to them).

### `categories`

`categories` -> `ok {"categories":["Movies","TV","Music","Software","Other"],"count":5}` - your category names only, in the order of Settings > Categories (never their folders, rules or library paths). Use them for the add-magnet picker and pass one back as `add <magnet> --direct --category <name>`. Same answer from the windowed app and the headless copy.

### `--client <id>` on `search` and `search-add`

Before 1.8 every caller shared one set of result ids: a search from a second phone (or Hub, or the PC's Search page) replaced the first phone's ids, and its `search-add r3` then failed with `error no search result called r3`. From 1.8:

- `search <words> [--n 10] [--cat ...] --client <id>` keeps this search's ids in that client's own set. `<id>` is 1-64 of `A-Z a-z 0-9 . _ : -` and is yours to choose - Hallow Remote should use one per phone / browser session (e.g. `remote:<session>`), Hub `hub`. A bad one: `error --client needs a name: 1-64 letters, digits, . _ : or -`.
- `search-add <rN> [--category <name>] --client <id>` only finds ids from **that client's** last search; another client's id answers `error no search result called rN (search again)`.
- A client's next search replaces only its own ids. Up to 32 clients are remembered; past that the one that searched / added least recently is forgotten (its `search-add` then asks to search again).
- The search answer gains `"client":"<id>"` (`null` without `--client`). Everything else in the answer is unchanged; ids are still `r<number>` and are never reused while the app runs.
- **Without `--client` nothing changes**: those callers share the default set, exactly as 1.3 - 1.7 (so an older Remote still works, with the old collision between such callers).
- The PC's own Search page and each signed-in web-interface session now have their own sets too, so they no longer wipe a phone's results (and a phone's search no longer touches theirs).
- `--client` can come anywhere after the words; it's never sent to an indexer.

## VPN on demand (1.9)

Added only - nothing above changes, and none of this relaxes the lock: torrents still never run without the VPN. Check `ping`'s `version` >= 1.9 first (older copies answer `error unknown command`).

### Commands

| Command | Answer |
|---|---|
| `vpn-auto` (or `vpn-auto status`) | `ok {vpnAuto}` - see below |
| `vpn-auto on` / `vpn-auto off` | turns auto-connect on / off (saved), starts the tries again; `ok {vpnAuto}` |
| `vpn-auto games on` / `vpn-auto games off` | "also while a game is running"; `ok {vpnAuto}` |
| `vpn-auto retry` | "the user acted": the back-off starts again from try 1 (asks at the next second if it may); `ok {vpnAuto}` |
| `p2p-only` (or `p2p-only status`) | `ok {p2pOnly}` - see below |
| `p2p-only on` / `p2p-only off` | "P2P servers only" (saved). With the adapter source (your own VPN app): `error "P2P servers only" needs Hallow VPN: ...` and nothing changes |
| `switch-p2p` | asks Hallow VPN `connect p2p --once` -> `ok`; `error Connect the VPN from Hallow VPN (it needs Windows' permission for NordLynx).` when Hallow VPN's next connect needs UAC (nothing is sent), `error Hallow VPN isn't running...`, or `error Hallow VPN: <its error>` |
| `menu` / `invoke switch-p2p` | the menu gains `{"id":"switch-p2p","label":"Switch to a P2P server","enabled":<held by P2P-only>}` |

`connect-vpn` (menu / web interface) is unchanged, except that it sends `connect p2p --once` instead of `connect fastest` while "P2P servers only" is on, and it counts as "the user acted" (the back-off starts again).

### `vpnAuto` (in `status`, status.json and `vpn-auto`)

```json
{"on":true,"inGames":false,"state":"waiting","tries":1,"maxTries":4,"nextTry":"2026-11-23T14:32:10","message":"Hallow VPN didn't connect yet - trying again at 14:32:10 (try 2 of 4)."}
```

- `on`: the effective setting (on by default when Hallow VPN is installed). `inGames`: also while a game runs.
- `state`: `off` (setting off, or your own VPN app), `idle` (nothing to run, or the leak drill is running), `connected`, `asked`, `waiting` (back-off), `connecting` (Hallow VPN says so), `uac` (its next connect needs Windows' permission - connect from Hallow VPN), `game`, `not-running`, `stopped` (4 tries without a connection - waits until the user acts).
- `tries` / `maxTries`: tries since the VPN was last up. Tries go now, after 30 s, 2 min and 5 min. `nextTry`: local time or `null`. `message`: the line the app shows under its lock banner (`null` = nothing to say).
- What is sent to Hallow VPN is always exactly `connect p2p --once`, and only when its status has `needsUac.connect == false`.

### `p2pOnly` (in `status`, status.json and `p2p-only`)

```json
{"on":true,"applies":true,"held":true,"serverP2p":false,"note":null}
```

- `on`: the saved setting. `applies`: it's in force (only with Hallow VPN as the source). `held`: torrents are stopped because Hallow VPN isn't on a P2P server (then `vpnLocked` is `true` as well). `serverP2p`: Hallow VPN's own `p2p` (`null` when unknown / not Hallow VPN). `note`: why it doesn't apply (your own VPN app), else `null`.

## Files status (1.15)

Check `ping`'s `version` >= 1.15 first. For Hallow Files' torrent badges; read only, arguments are ignored.

`files-status` -> `ok {"count":1,"torrents":[{"hash":"0123...","name":"Made.Up.Show.S01","savePath":"D:\Downloads\TV","state":"Downloading","status":"downloading","progress":0.4213,"downBps":524288,"upBps":81920,"eta":2369,"paused":false,"complete":false}]}`

- `savePath` + `name` = the torrent's top-level file (single-file torrents) or folder on disk, after renames and move storage. Torrents without a known place are left out.
- `state`, `status`, `progress`, `eta`, `paused`, `complete` mean the same as in `list`; sorted the same way.
- Hallow Files keeps this in memory only - never in its status.json or a log.

## Torrents on the phone (1.16)

Check `ping`'s `version` >= 1.16 first (Hallow Remote 1.27 says "Update Hallow Torrents to 1.16 or newer for this" otherwise). The app and the headless copy answer the same (RemoteApi.Pipe). `<hash>` follows the same rules as `pause` / `resume` (the full info hash or a unique start of it, 8+ hex characters, any case) with the same errors. `list` already has `eta` (seconds or `null`) - nothing else in `list` changed.

| Command | Answer |
|---|---|
| `details <hash>` | `ok {details}` - see below |
| `remove <hash> [--files]` | `ok {"hash":"<full hash>","removed":true,"files":false}`. With `--files` the downloaded data goes to the **Recycle Bin** (never a permanent delete; files moved into the library are left alone) and `"files":true`. If it left the list but the files couldn't all be moved, the answer adds `"problem":"<message>"`. Errors: the hash errors, `error usage: remove <hash> [--files] (files go to the Recycle Bin)` |
| `add-file <base64 of the .torrent bytes> [--category <name>]` | the same answer as `add` (`{"id":"<hash>","asking":false,"category":"Movies"}`) plus `"vpnLocked":true` while it waits for the VPN. Always added straight in (no Add window). Up to 4 MB decoded (the line is then about 5.6 MB - send it over the pipe, not `--cmd`). Waits for the VPN like every add - the lock is never relaxed. Errors: `error that isn't a .torrent file` (not base64, not bencoded, no readable info dictionary, cut off), `error that .torrent file is too big (4 MB at most)`, `error no category called X (Movies, TV, ...)`, `error --category needs a name`, `error That torrent is already in the list.` |

### `details`

```json
{
  "hash": "0123456789abcdef0123456789abcdef01234567",
  "name": "Made.Up.Show.S01",
  "state": "Downloading",
  "status": "downloading",
  "progress": 0.4213,
  "size": 2147483648,
  "done": 904726528,
  "down": 524288,
  "up": 81920,
  "ratio": 0.09,
  "eta": 2369,
  "peers": 3,
  "seeds": 12,
  "added": "2026-11-30T09:15:00",
  "category": "TV",
  "folder": "TV",
  "files": [ { "name": "Made.Up.Show.S01E01.mkv", "size": 1073741824, "progress": 0.6 } ],
  "moreFiles": 3
}
```

- `down` / `up` are the speeds (bytes per second; the same numbers as `downBps` / `upBps`, which are there too); `downloaded` / `uploaded` are the totals. `added` (and `completed`, `null` until it's finished) is local time.
- `folder` is the save folder's **last name only** (a drive root: its letter) - never a full path. `files[].name` is the path inside the torrent (`/` between folders); the first 200 files, and `moreFiles` (only there when there are more) says how many weren't sent. A magnet still getting info has no files yet.
- `state`, `status`, `progress`, `eta`, `paused`, `complete`, `flagged`, `vpnLocked` mean the same as in `list`.
- 1.10's `details` (why a magnet is stuck) answers here now: its engine fields stay (`magnet`, `engine`, `hasMetadata`, `peersFound`, `connected`, `trackers`, `dht`...), and MonoTorrent's own state is `engineState` (`state` is Hallow's text, like `list`). Tracker addresses can carry private passkeys - Hallow Remote passes only the fields above to a phone.

## Clean names and posters (1.17)

Check `ping`'s `version` >= 1.17. Nothing that was in `list` or `details` changed - the fields below are **added** to each torrent in `list` and to `details`, so an older Remote just ignores them (and a Remote must cope with them missing when Torrents is older: show `name` as before).

| Field | What |
|---|---|
| `kind` | `movie`, `episode`, `season` (a season pack), `series` (several seasons / complete series), `collection` (several films in one torrent), `other` |
| `kindLabel` | the chip's text: `Movie`, `Show` (an episode), `Pack` (season / series), `Collection`, `Other` |
| `title` | the clean title: `The Gilded Age`, `Wildwood` (`""` for nothing better than the raw name) |
| `line` | what to show as the row's title: `The Gilded Age · S4 E3 · Aint That Good News`, `Wildwood (2026)`, `Paper Lanterns · Season 1`; for `other` the raw name |
| `year` | a film's year (or a show's, when the name has one), else `null` |
| `season`, `seasonEnd` | `4` / `null`; a range `1` / `3` for "Seasons 1-3" |
| `episode`, `episodeEnd` | `3` / `null`; `7` / `8` for S01E07E08 |
| `episodeTitle` | `Aint That Good News` or `null` |
| `airDate` | a dated episode's date `2026-11-05` or `null` |
| `chips` | quality chips, in order: resolution, codec, audio, HDR - e.g. `["1080p","x265","5.1"]` (may be empty) |
| `groupKey` | shows only (`episode`, `season`, `series`): the same for every torrent of one show, e.g. `show:the gilded age` - group by it; `null` otherwise |
| `poster` | `true` when the PC has a small poster ready for it (`poster <hash>` returns it) |
| `posterKey` | when `poster` is true: the picture's id (20 hex, the same for every episode of a show) - keep one copy per key; it changes only if the picture is replaced (then `poster` answers with the new key) |

### `poster <hash>`

`<hash>` like `details`. The picture comes from the PC's picture cache only (it's never looked up for the phone); pictures off in Settings > Pictures = always `false`.

```
ok {"hash":"<full hash>","poster":true,"posterKey":"3f2a...","type":"image/jpeg","bytes":14211,"jpeg":"<base64>"}
ok {"hash":"<full hash>","poster":false}
```

The JPEG is at most 120 x 180 and **30 KB** (base64 about 40 KB). Errors: the hash errors, `error usage: poster <hash> (from list)`.

## Slow mode and Start now (1.19)

Check `ping`'s `version` >= 1.19. Everything is **added** - nothing in `list`, `details` or status.json changed meaning.

- `slow` / `slow toggle` (switch it), `slow on`, `slow off`, `slow status` (no change) -> `ok {"slow":bool,"downKBps":n,"upKBps":n}`. App and headless copy. Errors: `error usage: slow [on|off|toggle|status] (no argument = toggle)`.
- `force <hash> [on|off]` (`on` when left out): start it now without waiting for its turn in the queue, or put it back in the queue -> `ok {"hash","forced":bool,"paused":bool,"vpnLocked":bool}`. It still waits for the VPN. Pause ends it. Errors: the hash errors (as `pause`), `error usage: force <hash> [on|off]`, `error it has finished downloading (resume it to seed)`.
- `list`: each torrent gains `"forced"`; the top level gains `"slowMode"`. `details` gains `"forced"`.
- status.json / `status`: `slowMode`, `slowDownKBps`, `slowUpKBps`. `menu` gains `slow-mode` ("Turn slow mode on" / "off"), `invoke slow-mode` switches it.
