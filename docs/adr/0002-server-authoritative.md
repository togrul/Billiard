# ADR 0002: Nəticəni server hesablayır

**Qərar.** Matçda müştəri yalnız `Shot` (bucaq, güc, vint) göndərir. Server `ShotSim` ilə hesablayır, qaydaları tətbiq edir, nəticə və hash-i hər iki oyunçuya göndərir. Müştərilər eyni zərbəni yerli canlandırır; hash fərqli olsa server vəziyyəti qəbul edilir.

**Niyə.** Reytinq, turnir mükafatları və nömrəli əşyalar real dəyər daşıyır; müştəriyə etibar edən model (məsələn, Photon relay) saxtakarlığa açıqdır. Oyun növbəli olduğundan WebSocket kifayətdir, gecikmə hissi yaratmır.

**Ölçü.** `make sim`: bir qırış zərbəsi serverdə ~5 ms (bir nüvə). Minlərlə paralel matç bir serverə sığır.
