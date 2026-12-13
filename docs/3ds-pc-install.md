# 3DS › 신규 게임 설치

<p class="lead">PC에서 SD 카드에 게임을 바로 설치합니다. 본체에서 FBI로 설치하는 것보다 훨씬 빠르고, 게임마다 실행 언어를 고정할 수도 있습니다.</p>

<div class="spec">
<span>입력 <b>3DS · CCI · ZCCI · CIA · BCCI · BCIA</b></span>
<span class="key">키파일 <b>3DS 키파일 · movable.sed</b></span>
</div>

<div class="shot"><img alt="3DS 신규 게임 설치 화면" src="https://github.com/user-attachments/assets/51b6f999-6c66-45ba-846b-91b5a6d7d908"></div>

## 사용 순서

<div class="steps" markdown>

1. **SD 카드**에서 3DS SD 카드 드라이브를 고릅니다. 드라이브를 꽂거나 뽑으면 목록이 새로 고쳐집니다.
1. **movable.sed**는 드라이브 루트나 `gm9/out`에 있으면 자동으로 채워집니다. 없으면 오른쪽 버튼으로 직접 고르세요. ([얻는 방법](installation.md#movablesed))
1. 설치할 게임, 번들, 폴더를 목록에 끌어다 놓습니다. 번들은 머리글 줄 아래에 안의 파일들이 나옵니다.
1. 필요하면 줄마다 **강제 언어**를 고릅니다.
1. **설치**를 누릅니다.
1. 3DS에서 Homebrew Launcher로 `custom-install-finalize`를 실행합니다.

</div>

!!! danger "설치 후 custom-install-finalize를 꼭 실행하세요"
    이걸 실행해야 HOME 메뉴에 게임 아이콘이 생깁니다. SD 카드에 `3ds/custom-install-finalize.3dsx`가 없으면 RomForge가 복사해 둡니다.

## 강제 언어

일본판에 한글패치를 했는데 본체 언어 설정 때문에 영어로 나오는 경우에 씁니다. 줄의 **강제 언어**에서 언어를 고르면 설치가 끝날 때 `locale.txt`를 만들어 그 게임만 해당 언어로 실행되게 합니다.

- 게임 데이터에 실제로 들어 있는 언어만 고를 수 있습니다.
- 비워 두면(미선택) 본체 설정을 그대로 따릅니다.
- 제품 코드로 지역을 알 수 없는 게임은 언어 고정을 건너뛰고 로그에 남깁니다.

## 다시 설치할 때

같은 Title ID가 이미 SD 카드에 있으면 **지우고 다시 설치할지** 묻습니다. 취소하면 그 게임만 건너뛰고 나머지를 계속합니다. 번들 머리글 줄과 이미 100%인 줄은 건너뜁니다. 설치 중 취소하면 만들던 타이틀 폴더를 지워서 SD 카드에 반쯤 설치된 상태로 남지 않습니다.
