# Wii › 리팩

<p class="lead">Riivolution 패치를 디스크 이미지에 직접 구워 넣습니다. Riivolution 없이도 USB 로더나 Dolphin에서 패치된 게임을 그대로 실행할 수 있습니다.</p>

<div class="spec">
<span>입력 <b>ISO · WBFS · RVZ · WIA</b></span>
<span>출력 <b>ISO · WBFS · RVZ</b></span>
<span>패치 <b>Riivolution 폴더 · ZIP · 7Z · XML</b></span>
<span class="ok">키파일 <b>필요 없음</b></span>
</div>

<div class="shot"><img alt="Wii 리팩" src="https://github.com/user-attachments/assets/e30e4b23-d075-4188-a34c-802ee442f025"></div>

## 사용 순서

<div class="steps" markdown>

1. **Wii 디스크** 칸에 게임을 놓습니다. 여러 개를 놓으면 지원하는 첫 번째 파일만 씁니다. 제목, 배급사, ID, 지역이 표시됩니다.
1. **패치** 칸에 Riivolution 패치를 놓습니다. 클릭하면 **폴더 선택 / 파일 선택 (*.zip, *.7z, *.xml)** 메뉴가 나옵니다. 오른쪽에 패치 종류, 대상 게임 ID, 교체할 파일 수, 디스크와의 일치 여부가 표시됩니다.
1. **출력 포맷**을 고릅니다: ISO, WBFS (USB 로더), RVZ (Dolphin 전용 압축).
1. **작업 폴더**를 정하고 **언팩 + 리팩 (스트리밍 기반)**을 누릅니다.

</div>

결과는 작업 폴더에 `제목 [게임 ID]_Repack.확장자`로 저장되고, 끝나면 폴더가 열립니다.

## 패치

- 패치 XML의 **대상 게임 ID가 디스크와 맞아야** 합니다. 맞지 않으면 리팩할 때 오류가 납니다.
- XML에 정의된 파일 교체를 디스크 안에 반영해서 이미지를 다시 만듭니다.
- RVZ로 만들 때는 설정과 상관없이 압축 레벨 5로 고정됩니다. 더 높은 레벨이 필요하면 ISO로 만든 뒤 [변환](convert.md)에서 RVZ로 압축하세요.

## 세 가지 실행 버튼

| 버튼 | 동작 | 패치 |
|---|---|---|
| **언팩** | 디스크를 작업 폴더의 `unpacked`에 풉니다. | 적용 안 함 |
| **리팩 (폴더 기반)** | `unpacked` 내용으로 만듭니다. 디스크를 지정하지 않아도 됩니다. | 적용 |
| **언팩 + 리팩 (스트리밍 기반)** | 디스크에 풀지 않고 원본에서 바로 만듭니다. | 적용 |

디스크를 지정하지 않아도 작업 폴더에 `unpacked`가 있으면 그 게임 정보가 대신 표시됩니다.
