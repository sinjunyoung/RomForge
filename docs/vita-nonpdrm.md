# PS Vita › NoNpDrm 변환

<p class="lead">PKG 파일을 NoNpDrm 형식으로 바꿉니다. 같은 타이틀의 본편·업데이트·DLC는 하나로 묶어서 변환합니다.</p>

<div class="spec">
<span>입력 <b>PKG · 폴더</b></span>
<span>출력 <b>ZIP · 폴더 (타이틀 ID별)</b></span>
<span class="key">키 <b>work.bin · rif · zRIF</b></span>
</div>

<div class="shot"><img alt="PS Vita NoNpDrm 변환" src="https://github.com/user-attachments/assets/dba1413a-99d2-4a78-b9ff-8cffa0b1672d"></div>

## 사용 순서

<div class="steps" markdown>

1. PKG 파일이나 폴더를 목록에 끌어다 놓습니다. 폴더는 안의 PKG를 모두 찾고, PKG가 아닌 파일은 추가하지 않습니다.
1. 줄마다 키를 넣습니다. 업데이트는 같은 Title ID 본편의 키를 공유하므로 비워 둬도 됩니다.
1. **출력 형식**을 고릅니다. **ZIP**은 타이틀 ID마다 ZIP 하나, **폴더**는 타이틀 ID마다 폴더 하나입니다.
1. **출력 폴더**를 정하고 **시작**을 누릅니다. 끝나면 폴더가 열립니다.

</div>

## 알아둘 점

- 같은 Title ID의 App · Patch · Addcont는 한 그룹으로 묶입니다. 같은 종류를 다시 넣으면 기존 것을 대체합니다.
- 같은 그룹에 같은 종류의 PKG가 둘이거나 키가 없으면 로그에 오류를 남기고 멈춥니다.
- 키 자동 채우기 규칙은 [리팩](vita-repack.md#키)과 같습니다.
- 취소하면 만들던 출력은 지웁니다.
