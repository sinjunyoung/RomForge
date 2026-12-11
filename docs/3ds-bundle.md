# 3DS › 번들

<p class="lead">본편과 업데이트, DLC를 번들 파일 하나(BCCI · BCIA)로 묶거나, 번들을 원래 파일들로 다시 풉니다.</p>

<div class="spec">
<span>패키징 <b>3DS · CCI · ZCCI · CIA → BCCI · BCIA</b></span>
<span>언패키징 <b>BCCI · BCIA · BCXI → 원본 파일</b></span>
</div>

번들은 RomForge의 [리팩](3ds-merge.md), [신규 게임 설치](3ds-pc-install.md), [파일 뷰어](file-browser.md)에 그대로 넣을 수 있습니다. 게임 하나를 파일 하나로 관리하고 싶을 때 쓰세요.

<div class="shot"><img alt="3DS 번들 화면" src="https://github.com/user-attachments/assets/7d304cd5-7363-4a42-b96b-1484bac56172"></div>
<div class="shot"><img alt="3DS 번들 화면" src="https://github.com/user-attachments/assets/04ee07a7-6b25-46ce-9ed1-a8978f67ff90"></div>

## 패키징

<div class="steps" markdown>

1. 묶을 파일이나 폴더를 목록에 끌어다 놓습니다.
1. **시작**을 누릅니다.

</div>

- **메인 파일**(3DS · CCI · ZCCI)은 하나만 넣을 수 있고, 나머지는 CIA여야 합니다. 메인이 맨 위로 자동 정렬되고 그 아래 줄은 **의존** 파일(업데이트, DLC)로 표시됩니다.
- 최대 49개 파일까지 담을 수 있습니다.
- 메인 파일과 같은 폴더에 메인 파일 이름으로 만들어집니다. 확장자는 `.bcci`, 메인이 CIA면 `.bcia`입니다.

## 언패키징

<div class="steps" markdown>

1. 번들 파일이나 폴더를 목록에 끌어다 놓습니다. 번들에 든 파일 수가 함께 표시됩니다.
1. **시작**을 누릅니다.

</div>

- 번들 파일 옆에 번들 이름의 새 폴더로 풀립니다.
- 올바른 번들이 아닌 파일은 추가되지 않고 로그에 오류가 남습니다.
