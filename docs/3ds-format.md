# 3DS › 포맷 변환

<p class="lead">3DS·CCI, CIA, ZCCI를 서로 바꿉니다. 파일마다 결과 형식을 따로 고를 수 있습니다.</p>

<div class="spec">
<span>입력·출력 <b>3DS · CCI · CIA · ZCCI</b></span>
<span class="key">키파일 <b>3DS 키파일 · CIA 출력 시 certs.bin</b></span>
</div>

<div class="shot"><img alt="3DS 포맷 변환 화면" src="https://github.com/user-attachments/assets/1d1001ea-9118-4264-93f1-24c5aec09dff"></div>

## 사용 순서

<div class="steps" markdown>

1. 파일이나 폴더를 목록에 끌어다 놓습니다.
1. 줄마다 **출력** 열에서 결과 형식을 고릅니다.
1. **시작**을 누릅니다. 결과는 원본과 같은 폴더에 만들어집니다.

</div>

## 변환 조합

| 원본 | 출력 |
|---|---|
| 3DS · CCI | CIA, ZCCI |
| CIA | CCI, ZCCI |
| ZCCI | CCI, CIA |

- **CIA로 만들 때는 `certs.bin`이 필요합니다.** 없으면 그 줄은 오류로 남고 [certs.bin 추출](util-certs.md) 화면으로 넘어갑니다.
- ZCCI는 [설정 › 압축](settings.md#압축)의 ZCCI 방식(최고 속도 / 최대 압축률)으로 만듭니다.
- 같은 변환은 [변환](convert.md) 탭에서 다른 플랫폼 파일과 함께 할 수도 있습니다.
