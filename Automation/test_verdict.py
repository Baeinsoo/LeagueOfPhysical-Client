"""`unity command test status --json`의 답(표준 입력)을 읽어 한 줄 요약과 실패한 시험을 찍는다.

종료 코드: 0 모두 통과 / 1 실패 있음 / 8 오류·취소 등으로 끝남 / 75 아직 도는 중이거나 답이 없음
"""
import json
import sys

text = sys.stdin.buffer.read().decode("utf-8", "replace")
try:
    run = json.JSONDecoder().raw_decode(text[text.index("{"):])[0]
except ValueError:
    sys.exit(75)

status = run.get("status")
if status in (None, "pending", "running", "in_progress"):
    sys.exit(75)

s = run.get("summary") or {}
print(f'status="{status}" total="{s.get("total")}" passed="{s.get("passed")}" failed="{s.get("failed")}"')
for t in run.get("results") or []:
    if t.get("status") == "Failed":
        print("FAILED " + t["fullName"])
if status != "completed":
    print(run.get("message") or "이유가 적혀 있지 않다")
    sys.exit(8)
# 이름이 아니라 개수로 판정한다 — 준비 단계에서 깨지면 개수만 있고 시험 이름은 안 나온다.
sys.exit(0 if s.get("failed") == 0 and s.get("total") else 1)
