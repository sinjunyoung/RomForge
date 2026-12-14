# PS Vita › 복호화

<p class="lead">PKG와 NoNpDrm ZIP을 복호화해서 Vita3K에서 쓰는 구조(app · addcont · license)로 풉니다. 본편과 업데이트는 하나로 합칩니다.</p>

<div class="spec">
<span>입력 <b>PKG · ZIP · 폴더</b></span>
<span>출력 <b>app / addcont / license 폴더</b></span>
<span class="key">키 <b>PKG는 work.bin · rif · zRIF</b></span>
</div>

<div class="shot"><img alt="PS Vita 복호화" src="https://github.com/user-attachments/assets/8d8782b2-a2f1-4ee5-aa0f-5599e47516d5"></div>

## 사용 순서

<div class="steps" markdown>

1. PKG, ZIP, 폴더를 목록에 끌어다 놓습니다. App(본편), Patch(업데이트), Addcont(DLC) 배지로 구분됩니다.
1. PKG 줄의 키 칸에 zRIF 문자열을 붙여넣거나 `work.bin` · `.rif`를 끌어다 놓습니다.
1. **출력 폴더**를 정하고 **시작**을 누릅니다.

</div>

## 알아둘 점

- 본편과 업데이트는 하나씩만 둘 수 있고, 새로 넣으면 기존 것을 대체합니다. DLC는 콘텐츠마다 넣을 수 있습니다.
- 같은 Title ID의 파일은 본편 + 업데이트가 병합된 구조로 출력됩니다.
- 키 자동 채우기와 공유 규칙은 [리팩](vita-repack.md#키)과 같습니다. 업데이트는 같은 Title ID의 본편이 목록에 있으면 키 없이도 됩니다.
- 출력 폴더가 비어 있거나 키가 없는 PKG가 있으면 시작되지 않습니다.
- 취소하면 만들던 출력은 지웁니다.
