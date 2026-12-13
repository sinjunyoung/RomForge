# Switch › 새턴 NSP 변환

<p class="lead">세가 새턴 게임을 새턴 에뮬레이터 포워더 안에 넣어, Switch 홈 화면에서 바로 실행되는 NSP로 만듭니다.</p>

<div class="spec">
<span>게임 <b>CUE(+BIN) · CHD</b></span>
<span>베이스 <b>포워더 NSP · NSZ</b></span>
<span>출력 <b>NSP</b></span>
<span class="key">키파일 <b>prod.keys</b></span>
</div>

<div class="shot"><img alt="새턴 NSP 변환 화면" src="https://github.com/user-attachments/assets/fd598231-37cc-4eb4-843e-bee255a08caf"></div>

## 준비물

베이스로 쓸 새턴 에뮬레이터 포워더가 필요합니다. [base.nsz 받기](https://github.com/sinjunyoung/RomForge/releases/download/v1.3.0/base.nsz)

## 사용 순서

<div class="steps" markdown>

1. **CUE 파일** 칸에 게임의 CUE나 CHD를 놓습니다. 디스크 헤더를 읽어 게임명·게임 ID·버전이 채워지고, 게임 ID로 커버 이미지도 받아 옵니다.
1. **원본 NSP/NSZ** 칸에 베이스 포워더를 놓습니다. 한 번 지정하면 다음부터 자동으로 채워집니다.
1. **작업 폴더**를 정합니다. 비워 두면 프로그램 폴더의 `output`을 씁니다.
1. 게임명·배급사·커버를 확인하고, 필요하면 와이드 스크린·사운드 볼륨·Lz4 압축을 설정합니다.
1. **작업 시작**을 누릅니다. 결과는 `게임명 [타이틀ID]_Saturn.nsp`로 저장됩니다.

</div>

## 항목

| 항목 | 설명 |
|---|---|
| 커버 이미지 | 자동으로 못 받았으면 PNG·JPG·GIF·BMP·WEBP를 놓아 지정합니다. |
| 게임명 · 배급사 | 직접 고칠 수 있습니다. 게임명이 비어 있으면 시작되지 않습니다. |
| 게임 ID · 버전 | 디스크에서 읽은 값입니다. 읽기 전용. |
| NSP 타이틀 ID | 게임 ID로 계산한 고유 값입니다. 읽기 전용. |
| 와이드 스크린 | 와이드로 출력합니다. |
| 사운드 볼륨 | 60 · 80 · 100 · 120 % |
| Lz4 압축 | romfs를 Lz4로 압축해서 만듭니다. |

게임명·게임 ID·버전이 비어 있다면 헤더를 읽지 못한 것입니다. 새턴 디스크가 맞는지, BIN이 CUE와 같은 폴더에 있는지 확인하세요.

## 내부 동작

베이스를 언팩한 뒤 안에 들어 있던 더미 이미지를 지우고 새 게임으로 바꿉니다. CHD는 이때 CUE+BIN으로 풉니다. 같은 폴더에 `(CUE이름)_Switch.ini`를 만들어 와이드·볼륨 설정을 기록하고, 한국어 슬롯(없으면 첫 번째 언어)에 게임명·배급사·커버를 넣어 새 NSP로 만듭니다. 언팩한 임시 데이터는 성공 여부와 상관없이 지웁니다.

!!! note "지원하지 않는 타이틀"
    게임 ID `T-1315G`(통곡 그리고…)는 실기에서 실행되지 않아 막혀 있습니다.
