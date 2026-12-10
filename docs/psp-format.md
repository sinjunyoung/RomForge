# PSP › 포맷 변환

<p class="lead">PSP·PS1 이미지를 ISO, CSO, ZSO, CHD 사이에서 바꿉니다.</p>

<div class="spec">
<span>입력·출력 <b>ISO · CSO · ZSO · CHD</b></span>
<span class="ok">키파일 <b>필요 없음</b></span>
</div>

<div class="shot"><img alt="PSP 포맷 변환 화면" src="https://github.com/user-attachments/assets/4621afed-7f8f-4f82-b0e9-abc30c0af0c9"></div>

## 사용 순서

<div class="steps" markdown>

1. 파일이나 폴더를 목록에 끌어다 놓습니다.
1. 줄마다 결과 형식을 고릅니다. 지금 형식을 뺀 나머지 셋 중 하나입니다.
1. **시작**을 누릅니다. 결과는 원본과 같은 폴더에 확장자만 바뀐 이름으로 저장됩니다.

</div>

## 형식 고르기

| 형식 | 특징 |
|---|---|
| **CSO** | 압축률이 좋습니다. |
| **ZSO** | LZ4 기반이라 압축·해제가 빠르고 압축률은 CSO보다 조금 낮습니다. PS1에서도 많이 씁니다. |
| **CHD** | chdman 압축. 알고리즘은 [설정 › 압축](settings.md#압축)을 따릅니다. |

CSO ↔ ZSO는 ISO로 완전히 풀지 않고 바로 바꿔서 빠릅니다. CHD를 실기에서 인식하지 못할 때 CSO나 ZSO로 바꿔 쓰면 됩니다.
