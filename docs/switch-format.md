# Switch › 포맷 변환

<p class="lead">NSP, NSZ, XCI, XCZ를 서로 바꿉니다. 형식 교환과 압축·해제를 한 번에 처리하므로 중간 파일이 필요 없습니다.</p>

<div class="spec">
<span>입력·출력 <b>NSP · NSZ · XCI · XCZ</b></span>
<span class="key">키파일 <b>prod.keys</b></span>
</div>

<div class="shot"><img alt="Switch 포맷 변환 화면" src="https://github.com/user-attachments/assets/04f49baa-06c2-4244-9a9d-b328a6be5f3e"></div>

## 사용 순서

<div class="steps" markdown>

1. 파일이나 폴더를 목록에 끌어다 놓습니다.
1. 줄마다 **출력** 열에서 결과 형식을 고릅니다.
1. **시작**을 누릅니다. 결과는 원본과 같은 폴더에 만들어집니다.

</div>

## 변환 조합

| 원본 | 고를 수 있는 형식 | 기본값 |
|---|---|---|
| NSP | XCI · NSZ · XCZ | XCI |
| XCI | NSP · NSZ · XCZ | NSP |
| NSZ | NSP · XCI · XCZ | NSP |
| XCZ | XCI · NSP · NSZ | XCI |

NSZ ↔ XCZ처럼 압축된 형식끼리도, NSZ → XCI처럼 해제와 형식 교환이 겹치는 경우도 한 번에 끝납니다. NSZ·XCZ로 만들 때는 [설정 › 압축](settings.md#압축)의 레벨과 모드를 씁니다.

같은 변환은 [변환](convert.md) 탭에서도 다른 플랫폼 파일과 섞어서 할 수 있습니다.
