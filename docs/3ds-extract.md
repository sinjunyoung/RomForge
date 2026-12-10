# 3DS › 설치된 게임목록

<p class="lead">SD 카드에 설치된 게임을 CIA나 CCI 파일로 다시 꺼냅니다. HOME 메뉴에 게임이 안 보일 때 title.db를 복구하는 기능도 여기 있습니다.</p>

<div class="spec">
<span>출력 <b>CIA · CCI</b></span>
<span class="key">키파일 <b>3DS 키파일 · movable.sed · CIA 추출 시 certs.bin</b></span>
</div>

<div class="shot"><img alt="3DS 설치된 게임목록 화면" src="https://github.com/user-attachments/assets/71c1e7ce-ad0c-4c7c-9d3e-966d377043c5"></div>

## 사용 순서

<div class="steps" markdown>

1. **SD 카드**와 **movable.sed**를 지정합니다. ([movable.sed 얻는 방법](installation.md#movablesed))
1. **게임목록 불러오기**를 누릅니다. 설치된 타이틀이 이름순으로 나오고, 이름·배급사·아이콘을 읽어 옵니다.
1. 검색 칸(게임명, 배급사, Title ID)과 **전체 · 본편 · 업데이트 · DLC** 버튼으로 목록을 좁힙니다.
1. 게임을 우클릭해서 **CIA로 추출** 또는 **CCI로 추출**을 고르고 저장 위치를 지정합니다.

</div>

## 추출 규칙

- **CCI는 본편만** 됩니다. 업데이트·DLC는 CIA로만 꺼낼 수 있고, 선택한 줄에 업데이트·DLC가 섞여 있으면 CCI 메뉴가 나오지 않습니다.
- 한 번에 하나씩 추출합니다. 여러 줄을 선택해도 마지막으로 클릭한 게임만 추출됩니다.
- 매번 저장 창이 뜨며, 기본 이름은 게임명입니다.
- **CIA 추출에는 `certs.bin`이 필요합니다.** 없으면 [certs.bin 추출](util-certs.md) 화면으로 넘어갑니다.
- 진행 상황은 아래 상태 표시줄에 나오고, 취소 버튼으로 멈출 수 있습니다.

## title.db 복구

본체에서 설치한 게임이 HOME 메뉴에 나오지 않거나 title.db 오류로 인식되지 않을 때 **title.db 복구**를 누르세요.

- SD 카드에 설치된 타이틀을 기준으로 `title.db`와 `import.db`를 새로 만듭니다.
- 기존 파일은 확인을 받은 뒤 지웁니다. 게임 파일은 건드리지 않습니다.
- 정상적으로 인식되고 있다면 누를 필요가 없습니다.
