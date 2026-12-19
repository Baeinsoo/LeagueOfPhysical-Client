# LeagueOfPhysical-Client

Unity 클라이언트. 여러 repo에 걸친 문서와 공통 규칙은 형제 repo [`league-of-physical`](https://github.com/Baeinsoo/league-of-physical)에 있다.

## 폰에서 "끌려 내려간다" 같은 어긋남을 조사하는 법

개발 빌드 폰은 서버와 2 cm 넘게 어긋난 순간을 `[ReconSpike]` 줄로 파일에 남긴다(`NetDiagFileLog`).
서버는 판이 끝날 때 늦게 온 날갯짓 요약을 `[LateFlap]` 줄로 남긴다. 둘을 같이 보면 원인이 갈린다.

### 1. 폰 로그 꺼내기 (iOS)

맥과 폰이 **같은 공유기**에 있어야 하고, 폰 잠금을 풀어 둔다. 기기 id는 `xcrun devicectl list devices`로 확인한다.

```bash
export DEVELOPER_DIR=/Applications/Xcode-26.6.0.app/Contents/Developer
ping -i 0.5 <폰 IP> >/dev/null &      # 폰 Wi-Fi 절전을 깨워 둔다. 이게 없으면 devicectl이 "unavailable"
xcrun devicectl device info files --device <기기 id> --domain-type appDataContainer \
  --domain-identifier com.BAEGames.LeagueOfPhysical --subdirectory Documents/netdiag
xcrun devicectl device copy from --device <기기 id> --domain-type appDataContainer \
  --domain-identifier com.BAEGames.LeagueOfPhysical --source Documents/netdiag/<파일> --destination ./netdiag.log
```

파일 이름은 UTC 시각이다. 손으로 꺼낼 땐 파일 앱 › 나의 iPhone › LeagueOfPhysical › netdiag.

**폰이 끝내 안 잡힐 때:** 맥에서 `tailscale status`로 폰을 본다. 폰 주소가 집 공유기(`172.30.1.x`)가 아니라
이동통신망 주소로 잡혀 있으면, Wi‑Fi 표시만 떠 있고 실제 통신은 데이터로 나가는 상태다. 폰 재시작으로 풀렸다(12-19).

### 2. 서버 `[LateFlap]` 잡기 (dev)

방 서버(room-pod)는 판이 끝나면 지워지고 로그도 사라진다. **판을 시작하기 전에** 받아 두기를 걸어 둔다.

```bash
ssh -i ~/.ssh/iwinv_lop root@115.68.178.46 '
  seen=""; while true; do
    for p in $(kubectl get pods --no-headers | awk "/^room-pod/{print \$1}"); do
      case " $seen " in *" $p "*) continue;; esac; seen="$seen $p"
      ( kubectl logs -f $p --timestamps 2>/dev/null | sed "s/^/[$p] /" ) &
    done; sleep 0.5; done' > devroom.log
```

판이 끝나면 `grep LateFlap devroom.log`. 날갯짓 몇 번이 제때(`onTime`) 왔고, 몇 번이 늦어 다음 틱에 구제(`rescued`)되거나 버려졌는지 나온다.

### 3. 읽는 법

| 폰 `[ReconSpike]` | 뜻 |
|---|---|
| `jump=True`인 틱에서 0.2~0.43 m 아래로, 한두 줄 | 날갯짓이 서버에 1틱 늦게 닿았다. 정상 범위 |
| 같은 모양이 여러 줄 이어지며 수 m | 날갯짓이 여러 틱 늦었다. `timing[...]`의 `prune`·`seqGap`이 0이 아니면 네트워크에서 입력이 늦거나 사라졌다 |

끌린 거리 ≈ 늦은 틱 수 × (10.125 + 그때 낙하 속도) × 0.02초. 1틱이면 많아야 0.43 m(몸 반 마리)다.
`rtt`는 5초 평균이라 순간 튐을 숨기고, `timing[...]`은 0.5초마다 오는 요약이라 그 순간보다 조금 낡았을 수 있다.

12-19 실제 사례: Tailscale VPN을 켠 판은 입력이 최대 14틱 늦어 몇 m씩 끌렸고(`prune` 15), VPN을 끈 판은 180번 중 0번 늦었다.
