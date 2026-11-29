# Admin API (server `/admin/*`)

The admin panel (`admin/`, runs on the operator's own computer) reads and changes everything only through this API.
Every call: `Authorization: Bearer <Admin:Token>`; optional `X-Admin-User: <panel user email>` (written to the audit log).
JSON, camelCase unless noted. Times are ISO-8601 UTC. Positions are **millimetres** (ints) from the table centre,
+x to the right, +y towards the top cushion. Errors: `400 {error}`, `404`, `401`.

Every POST/PUT/DELETE is written to the audit log (`GET /admin/audit`).

## Existing
| Call | Notes |
|---|---|
| `GET /admin/kpis?days=14` | `{days:[{day,dau,newPlayers,sessions,matches,purchases,revenueUsd,arpdau}], games:[{game,matches}] (8ball\|9ball\|pyramid\|snooker, in the window), retention:{d1,d7}, online, rooms, players, openFlags, activeVip}` (activeVip = VIP subscriptions running now) |
| `GET /admin/players?q=&page=&sort=created\|rating&banned=0\|1` | `{page, players:[{id,handle,name,rating,wins,losses,createdAt,bannedAt,chalk,gold,online,vipUntil}]}` (50 per page; vipUntil = end of a running VIP, else null) |
| `GET /admin/players/{id}` | `{player, balances, items, equipped, matches, purchases, flags, ledger, likes, progress, club, pass, trophies, online, vip}` (see below; vip = `{active,store,originalId,product,expiresAt,autoRenew,state: active\|canceled\|grace\|retry\|expired\|refunded,since}` or null) |
| `POST /admin/players/{id}/grant` | `{currency: chalk\|gold, amount, reason}` → `{balance}` · 400 `not_enough` |
| `POST /admin/players/{id}/ban` `{reason}` · `POST /admin/players/{id}/unban` | |
| `GET /admin/flags?status=open\|cleared\|confirmed` · `POST /admin/flags/{id}` `{status, note}` | flag rows now also carry `matchIds` (the player's last 5 match ids, newest first) |
| `GET /admin/purchases?page=` | |
| `GET /admin/events?days=7` | |
| `POST /admin/push` | `{title, body, playerId?, segment?}` → `{sent, apple, google}` (segment below) |

`GET /admin/players/{id}` additions:
- `progress`: `{xp, streak, bestStreak, matches, pots, bestRun, cleanWins, cupWins, maxRating, loginStreak}` or null
- `club`: `{id, name, code, owner}` or null
- `pass`: `{season, xp, premium}` or null (current season)
- `trophies`: `[{kind, place, label, createdAt}]`
- `online`: bool
- `matches` rows (snake_case, as before): `match_id, game, kind, won, shots, pot_shots, pots, decide_ms, opponent_id, at` (+ `opponent_name`; `game` from the match, 8ball when unknown)

## Players: more actions
| Call | Body → result |
|---|---|
| `POST /admin/players/{id}/items` | `{itemId, reason}` → `{ok}` · 400 `unknown_item` / `already_owned` / `limited_sold_out` (gives the next serial for limited items) |
| `DELETE /admin/players/{id}/items/{itemId}` | → `{ok}` (also unequips it; defaults cannot be removed: 400 `default_item`) |
| `POST /admin/players/{id}/rename` | `{name}` (2–16 chars) → `{ok}` |
| `POST /admin/players/{id}/rating` | `{rating, reason}` (0–4000) → `{ok}` |
| `POST /admin/players/{id}/kick` | → `{ok, wasOnline}` (the phone gets error "kicked" and is disconnected; it can log in again) |

## Ledger
`GET /admin/ledger?playerId=&currency=&page=` → `{page, rows:[{playerId, name, currency, amount, reason, createdAt}]}` (100 per page, newest first)

## Matches and replays
`GET /admin/matches?q=&kind=&game=&page=` (q = match id, player id, handle or name; kind = ranked|friend|cup|practice|…; game = 8ball|9ball|pyramid|snooker)
→ `{page, matches:[{id, game, kind, at, players:[{id,name}|null, {id,name}|null], winner, reason, shots}]}` (50 per page)

`game` is the match's game: `8ball`, `9ball`, `pyramid` (free pyramid, Russian billiards) or `snooker`; matches stored before it existed are `8ball`.
`reason` for a won game: `eight` / `eight_foul` / `eight_pocket` (8-ball; the last: the 8 dropped in a pocket that was not called), `nine` (9-ball, a legal 9), `points` (pyramid, 8 points), `frame` (snooker: the black, or a lead the other can no longer catch); or `resign`, `left`.

`GET /admin/matches/{id}` → `{match:{id, game, kind, at, players, winner, reason, shots}, stats:[{playerId, name, won, shots, potShots, pots, decideMs}], replayText}`

`GET /admin/matches/{id}/replay` → the whole match re-simulated by the server's own physics (identical to what was played).
The table, rack and rules follow the replay's game: the pyramid table has narrower pockets and bigger balls, so draw the
`table` (pockets, `ballRadius`) from this response rather than from constants. Ball counts: 16 (8-ball, pyramid), 10 (9-ball), 22 (snooker: 0 cue, 1..15 reds, 16..21 yellow, green, brown, blue, pink, black; 48 mm balls, narrow pockets).
```json
{
  "id": "…", "game": "8ball", "ballCount": 16, "fps": 30, "valid": true, "mismatchAt": -1,
  "table": { "halfWidth": 635, "halfLength": 1270, "ballRadius": 29, "pockets": [{"x": -655, "y": -1290, "r": 60}],
             "cushions": [{"ax": …, "ay": …, "bx": …, "by": …}] },
  "players": [{"id":"…","name":"…"}, null],
  "start": [[x,y], [x,y], …],          // ballCount balls (0 = cue ball / pyramid striker), null = off the table
  "steps": [{
     "i": 0, "by": 0, "kind": "shot",   // shot | timeout | resign
     "ball": 0,                         // the ball the cue struck: 0, except in pyramid after the break (any ball)
     "shot": {"angle": 1.5708, "power": 820, "spinX": 0, "spinY": -300},   // angle in radians, 0 = +x, counter-clockwise; power 1–1000
     "placeCue": {"x": 0, "y": -800},   // ball in hand only, else null
     "frames": [[[x,y]|null ×ballCount], …],   // 30 per second, first = before the stroke, last = at rest
     "events": [{"t": 0.42, "type": "ball|cushion|pocket", "a": 0, "b": 3}],
     "potted": [3, 11],                 // object balls that dropped; 0 = the cue ball (pyramid: the striker) went in too
     "foul": "None", "keptTurn": true,
     "turnAfter": 0, "groups": ["None","None"], "winner": -1,   // groups: 8-ball only
     "score": [3, 1]                    // pyramid and snooker: points after the step; null in the other games
  }]
}
```

## Live
`GET /admin/live` → `{online, queue, rooms:[{id, game, kind, round, startedAt, turn, shots, spectators, seats:[{playerId, name, rating, bot, connected}]}], cups:[{id, kind: quick|daily|gp_final, size, round, rounds, started, entries:[{playerId, name, bot, out, place}]}]}`

`GET /admin/live/{roomId}` → `{id, game, kind, table, balls:[[x,y]|null ×ballCount], turn, groups, score:[s0,s1], ballInHand, breakShot, shots, secondsLeft, finished, winner, seats}` (poll ~1 s; 404 when the room is gone)

## Catalog, economy, live-ops
`GET /admin/catalog` → `{items:[{id, name, slot, type, rarity, chalk, gold, limited, sold, owners, earnOnly, free, isDefault}], bundles:[{id, items, priceGold, listGold, priceUsd, availability, event, product}], goldPacks:[{product, gold, priceUsd}], events:{name:{from,to}}}`

`POST /admin/catalog/{itemId}/price` `{chalk, gold}` (one of them 0) → `{ok}`: writes economy.json and reloads.

Catalog editor (`AdminCatalog.cs`; every write saves catalog.json and economy.json together or not at all, keeps both in `.history`, and sends the new catalog to every phone online):
- `GET /admin/catalog/schema` → `{types:{<type>:{slot, slots, count, fields:{<key>:{kind: color|list|word, values}}, style:{<key>: text|list|bool|number}}}, packs, events}`: the item form's fields, read off the items already in the catalog.
- `GET /admin/catalog/items/{id}` → `{item, style, chalk, gold}` (the item exactly as catalog.json has it).
- `PUT /admin/catalog/items/{id}` `{item, style?, chalk, gold}` → `{ok, created}`: makes or replaces an item. `style` absent: the card style stays; `{}`: removed. Item names `nameEn/nameRu/nameTr` are optional.
- `POST /admin/catalog/items/{id}/hidden` `{hidden}`: off the shop; owners keep and wear it, `buy` answers `not_for_sale`.
- `DELETE /admin/catalog/items/{id}`: only an item nobody owns, not default, not in a bundle / pack / aura (`owned: hide it instead`, `used by <id>`).
- `GET|PUT /admin/catalog/bundles/{id}` `{bundle, style?, gold, list, usd}`, `POST …/hidden`, `DELETE` (not when sold or a store product).
Pictures for an item go through `/admin/content` (`DesignArt/card-<id>`, `DesignArt/<id>`, `CueSkins/<id>`, `Felts/<id>`).

`GET /admin/liveops/events` → `{events:{name:{from,to,name,nameEn,nameRu,nameTr,countries,theme,tone,quests,cupGame,cupHour,cupMinute}}, now}` · `PUT /admin/liveops/events` `{events:{name:{from,to,countries?}}}` → `{ok}` (writes economy.json "events", keeping each event's other fields; `countries` given replaces them, `[]` = everyone; reloads; a bundle's event must keep a window and the calendar rules of docs/LIVEOPS_CALENDAR.md must hold: 400 with the reason)

Raw config files (economy, catalog, progression):
- `GET /admin/config` → `{files:[{name, modifiedAt, size}]}`
- `GET /admin/config/{name}` → `{name, json, modifiedAt, history:[{stamp, size}]}` (`json` is the file text)
- `PUT /admin/config/{name}` `{json}` → `{ok}` or `400 {error}`: validated by loading it exactly as the server does at start, then by the save-only checks (`Economy.CheckForAdmin`, `Progression.CheckAgainst`: reward items must exist in the catalog, game names must be known, cup sizes powers of two, pass rewards within its levels, one prize per place, quest kinds and achievement stats the server counts, season-end rewards only for existing leagues, daily-shot tables only for known games with 1–10 tries and three difficulty multipliers, gold-pack products distinct, the lowest league at rating 0; these run on every save and restore, never at start, so an old file never stops the server); a copy of the old file goes to `history` (`<config>/.history`, last 50); the running server switches to it at once and every phone online gets the new prices (message `prices`)
- `POST /admin/config/{name}/restore` `{stamp}` → `{ok}`

## Competition and social
- `GET /admin/leaderboard?country=&page=` → `{page, rows:[{rank, id, name, rating, wins, losses, country, city}]}` (100 per page)
- `GET /admin/grandprix?weekend=` → `{weekend, current, weekends:[…recent], top:[{playerId, name, points, matches}], paid, finalists}`
- `GET /admin/trophies?page=` → `{page, rows:[{playerId, name, kind, place, label, createdAt}]}`
- `GET /admin/season` → `{season, name, secondsLeft, levels, passPlayers, premium, premiumPlus}`
- `GET /admin/dailyshot?days=14` → `{days:[{day, players, attempts, solved, games:{8ball|9ball|pyramid|snooker:{players, attempts, solved}}}], today, puzzles:[{game, kind, target, pocket, via, solutions, grid, difficulty, band, attempts, chalk, ms}]}` (players: distinct per day; puzzles: today's per table, ms = time to make, -1 not yet made)
- `GET /admin/weeklyshot?week=` → `{week, current, next, source, puzzle:{game, seed, kind, target, pocket, via, difficulty, solutions, grid, halfWidth, halfLength, radius, balls:[{i,x,y}]}, players, solvers, attempts, solveRate, top:[{rank, playerId, name, attempts, solvedAt, trophy, item}], spread:[{attempts, players}], paid, weeks:[{week, game, source, players, solvers, attempts, paid}], rules}` (Həftənin zərbəsi; week = bazar ertəsi, Bakı vaxtı)
- `POST /admin/weeklyshot/preview` `{game, seed? | day? (yyyy-MM-dd, o günün günün zərbəsi) | random?}` → puzzle; `PUT /admin/weeklyshot` `{week?, game, seed? | day? | random?}` → bu və ya gələn həftənin tapmacası (bu həftəninki cəhd olunubsa 409 `has_attempts`, keçmiş həftə 400 `week_over`)
- `GET /admin/clubs?q=&page=` → `{page, clubs:[{id, name, code, owner:{id,name}|null, members, createdAt}]}`
- `GET /admin/clubs/{id}` → `{club, members:[{id, name, rating, joinedAt}]}`
- `DELETE /admin/clubs/{id}/members/{playerId}` → `{ok}` (the owner passes to the longest member; an empty club closes)
- `DELETE /admin/clubs/{id}` → `{ok}`

## Push segments
`segment`: `{country?, minRating?, maxRating?, inactiveDays?}` (inactiveDays = no session for at least N days).
`POST /admin/push/preview` `{playerId?, segment?}` → `{players, reachable, devices}` (players in the segment, how many of them have a device, devices)

## Operations
- `GET /admin/audit?page=` → `{page, rows:[{id, at, user, action, target, detail}]}`
- `GET /admin/system` → `{version, startedAt, uptimeSeconds, schemaVersion, dbSizeBytes, online, rooms, queue, configDir, memoryMb, push:{apple, google}, store:{apple, google}}`

## 29.11.2026 əlavələri
- `GET /admin/crashes?days=7` — çökmə qrupları (fingerprint, kind, message, count, players, versions, platforms, firstSeen, lastSeen); `GET /admin/crashes/{fingerprint}` — son 20 nümunə (stack, device, version, screen, playerId).
- `GET /admin/content` — serverdəki şəkillər; `PUT /admin/content/{yol}` (bədən: PNG/JPEG baytları, ≤ 4 MB; yol `DesignArt|CueSkins|Felts|Table3D|AnimatedArt|BallSets/<id>` / `<ad>.png|jpg`); `DELETE /admin/content/{yol}`.
- `GET /admin/shares?days=7` — paylaşılan zərbələr (baxış sayı ilə); `POST /admin/shares/{id}/feature` `{featured: true|false}` — həftənin zərbəsini sanc/götür.
- `GET /admin/players/{id}` cavabında `games`: digər oyunların reytinqi (`game, rating, wins, losses, maxRating`).
- `GET /admin/season` cavabında `closed` (bağlanmış mövsümlər, liqalar üzrə sayı) və `seasonEnd` (minMatches, softReset).
- Bütün `/admin/*` ünvan başına dəqiqədə 600 sorğu ilə məhdudlaşır (`Limits:AdminPerMinute`).
