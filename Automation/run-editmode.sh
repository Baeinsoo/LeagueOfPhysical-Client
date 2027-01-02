#!/usr/bin/env bash
# EditMode 시험을 사람 손 없이 끝까지 돌린다 — 씬이 "수정됨"이라 "Scene(s) Have Been Modified" 창이 떠서
# 메인 스레드가 멈추는 일을 미리·도중에 처리한다. 에디터 창은 뒤에 있어도 되고, 앞으로 올리지 않는다.
#
#   Automation/run-editmode.sh [--project LeagueOfPhysical-Server] [--filter 이름]
#
# 씬이 수정됨일 때 버리는 것은 두 경우뿐이다(사용자 상시 허락, 메모리 entrance-layout-noise-reload-ok):
#   ① 경로 없는 씬(Untitled) — 시험이 남긴 임시 씬
#   ② 마지막 기록이 "Driving RectTransform" — UI 레이아웃이 저절로 바꾼 흔적
# 그 밖의 수정은 사람의 작업일 수 있으니 버리지 않고 멈춘다.
set -u
PROJECT="LeagueOfPhysical-Client"
FILTER=""
while [ $# -gt 0 ]; do
  case "$1" in
    --project) PROJECT="$2"; shift 2 ;;
    --filter) FILTER="$2"; shift 2 ;;
    *) echo "모르는 인자: $1"; exit 64 ;;
  esac
done

HERE="$(cd "$(dirname "$0")" && pwd -W)"
ROOT="C:/Users/re5na/workspace/LOP/$PROJECT"
export MSYS_NO_PATHCONV=1

ucmd() { timeout 60 unity command "$@" --project-path "$ROOT" 2>&1; }
# eval의 반환값 한 줄. --json이면 문자열이 따옴표로 싸여 나온다.
evaluate() { ucmd script eval --code "$1" --json | grep '^"' | head -1 | sed 's/^"//; s/"$//'; }

# 수정됨 판정 — "clean" / "discardable <경로>" / "keep <이유>"
SCENE_CHECK='var s=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
for (int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++){var x=UnityEngine.SceneManagement.SceneManager.GetSceneAt(i); if(x.isDirty){s=x;break;}}
if(!s.isDirty) return "clean";
string undo=UnityEditor.Undo.GetCurrentGroupName();
if(string.IsNullOrEmpty(s.path)) return "discardable untitled";
if(undo=="Driving RectTransform") return "discardable "+s.path;
return "keep "+s.path+" undo="+undo;'

ensure_alive() {
  for i in 1 2 3; do
    [ "$(evaluate 'return "alive";')" = "alive" ] && { ucmd editor set_auto_tick --enabled true >/dev/null; return 0; }
    sleep 5
  done
  echo "에디터가 명령을 받지 않는다 — 떠 있는 창이 있는지 보고, 없으면 에디터를 다시 켜야 한다"; return 1
}

clean_scene() {
  state=$(evaluate "$SCENE_CHECK")
  case "$state" in
    clean) return 0 ;;
    discardable*)
      echo "씬 정리: $state → Entrance를 저장 없이 다시 연다"
      evaluate 'UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Entrance.unity", UnityEditor.SceneManagement.OpenSceneMode.Single); return "ok";' >/dev/null
      return 0 ;;
    *) echo "씬이 수정됨($state) — 사람의 작업일 수 있어 시험을 시작하지 않는다"; return 1 ;;
  esac
}

# 시험 도중 뜬 "Scene(s) Have Been Modified" 창 처리 — 버려도 되는 수정이면 Don't Save, 아니면 Cancel.
handle_modal() {
  powershell -NoProfile -ExecutionPolicy Bypass -File "$HERE/scene-modal.ps1" -Project "$PROJECT" -Mode probe 2>/dev/null | grep -q '^modal' || return 0
  # 모달이 메인 스레드를 잡아 eval을 못 하므로 창 제목의 씬 이름으로 가른다.
  title=$(powershell -NoProfile -ExecutionPolicy Bypass -File "$HERE/scene-modal.ps1" -Project "$PROJECT" -Mode title 2>/dev/null)
  if echo "$title" | grep -q " - Untitled - "; then
    powershell -NoProfile -ExecutionPolicy Bypass -File "$HERE/scene-modal.ps1" -Project "$PROJECT" -Mode dontsave >/dev/null
    echo "도중에 뜬 저장 창: 시험이 남긴 Untitled → Don't Save"
  else
    powershell -NoProfile -ExecutionPolicy Bypass -File "$HERE/scene-modal.ps1" -Project "$PROJECT" -Mode cancel >/dev/null
    echo "도중에 뜬 저장 창: $title → Cancel(사람 판단 필요)"; return 1
  fi
}

ensure_alive || exit 2
r=$(evaluate 'return UnityEditor.EditorApplication.isPlaying+" "+UnityEditor.EditorApplication.isCompiling;')
[ "$r" = "False False" ] || { echo "재생 중이거나 컴파일 중이다($r) — 시험을 시작하지 않는다"; exit 3; }
clean_scene || exit 4

started=$(ucmd test run --mode editor --async-tests true --timeout 1800 ${FILTER:+--filter "$FILTER"} --json)
RUN_ID=$(printf '%s' "$started" | grep -oE '"id": *"[0-9a-f]+"' | head -1 | grep -oE '[0-9a-f]{8,}')
[ -n "$RUN_ID" ] || { echo "시험을 시작하지 못했다: $started"; exit 7; }

# 결과는 에디터에게 직접 묻는다 — TestResults.xml은 다른 체크아웃(LOP-2)의 에디터도 같은 자리에 써서 섞인다.
summary=""
for i in $(seq 180); do   # 최대 30분
  sleep 10
  handle_modal || exit 5
  summary=$(ucmd test status --id "$RUN_ID" --detail failures --json | python -I -X utf8 -c '
import json, sys
text = sys.stdin.buffer.read().decode("utf-8", "replace")
try: run = json.JSONDecoder().raw_decode(text[text.index("{"):])[0]
except ValueError: sys.exit()   # 아직 답이 없다
if run.get("status") in (None, "pending", "running", "in_progress"): sys.exit()
s = run.get("summary") or {}
print("status=\"%s\" total=\"%s\" passed=\"%s\" failed=\"%s\"" % (run["status"], s.get("total"), s.get("passed"), s.get("failed")))
for t in run.get("results") or []:
    if t["status"] == "Failed": print("FAILED " + t["fullName"])')
  [ -n "$summary" ] && break
done
[ -n "$summary" ] || { echo "30분 안에 결과가 안 나왔다"; exit 6; }
sleep 2
handle_modal   # 끝나고 원래 씬으로 돌아갈 때 뜨는 창
printf '%s\n' "$summary"
case "$summary" in *FAILED*) exit 1 ;; status=\"completed\"*) exit 0 ;; *) exit 8 ;; esac
