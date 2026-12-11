# 변환

<p class="lead">플랫폼이 다른 파일을 한 목록에 섞어 넣고, 파일마다 원하는 결과 형식을 골라 한 번에 변환합니다. 압축과 해제도 여기서 함께 처리합니다.</p>

<div class="spec">
<span>Switch · Wii U · GC/Wii · 3DS · PS · CHD · CD 이미지</span>
<span class="key">키파일 <b>플랫폼에 따라 필요</b></span>
</div>

<div class="shot"><img alt="변환 화면" src="https://github.com/user-attachments/assets/fa5ec50b-5ede-484b-913a-4f1124544e15"></div>

## 사용 순서

<div class="steps" markdown>

1. 파일이나 폴더를 목록에 끌어다 놓습니다. 플랫폼에 따라 타이틀 이름과 아이콘이 함께 표시됩니다.
1. 줄마다 **출력** 열의 콤보박스에서 결과 형식을 고릅니다.
1. 필요하면 **출력 폴더 변경**을 켜고 저장 위치를 정합니다. 끄면 원본과 같은 폴더에 만들어집니다.
1. **시작**을 누릅니다.

</div>

## 변환 가능 조합

| 플랫폼 | 입력 | 출력 |
|---|---|---|
| **Switch** | NSP · NSZ · XCI · XCZ | 나머지 세 형식 중 하나 |
| **Wii U** | WUP 폴더 | Loadiine, WUA |
| | Loadiine 폴더 | WUP, WUA |
| | WUD · WUX | WUA, WUP, Loadiine |
| | WUA | WUP, Loadiine |
| **GC/Wii** | ISO(GC/Wii) · GCM · WBFS · WIA · GCZ | RVZ |
| | RVZ | ISO(GC/Wii), WBFS |
| | ISO(Wii) ↔ WBFS | 서로 변환 |
| **3DS** | 3DS · CCI | CIA, ZCCI |
| | CIA | CCI, ZCCI |
| | ZCCI | CCI, CIA |
| **PS** | ISO · CSO · ZSO · CHD(ISO 기반) | 나머지 세 형식 중 하나 |
| | PBP | CUE+BIN |
| **CHDMAN** | ISO(표준) · CUE+BIN · GDI+BIN+RAW · CCD+IMG+SUB | CHD |
| | CHD | ISO, CUE+BIN, GDI+BIN+RAW |
| **CD 이미지** | MDF+MDS · CCD+IMG+SUB | BIN+CUE, ISO |
| | BIN+CUE (단일 트랙) | ISO |

## 넣을 수 있는 파일

`.nsp` `.xci` `.nsz` `.xcz` `.cci` `.cia` `.3ds` `.zcci` `.wud` `.wux` `.wua` `.mds` `.ccd` `.pbp` `.iso` `.cue` `.gdi` `.chd` `.gcm` `.wbfs` `.gcz` `.wia` `.rvz` `.cso` `.zso`

폴더를 놓았을 때 그 폴더가 **WUP 폴더**나 **Loadiine 폴더**(`code` · `content` · `meta`가 모두 있는 구조)면 폴더 전체가 한 줄로 들어갑니다. 그 밖의 폴더는 안을 뒤져서 지원하는 파일만 각각 추가합니다.

## 플랫폼별 참고

=== "Switch"

    - 모든 변환에 `prod.keys`가 필요합니다.
    - NSZ·XCZ로 만들 때는 [설정 › 압축](settings.md#압축)의 레벨과 모드를 씁니다.
    - NSZ → XCZ처럼 압축된 상태끼리도 중간 파일 없이 바로 바뀝니다.

=== "3DS"

    - `aes_keys.txt`, `boot9.bin`이 필요하고, 타이틀에 따라 `seeddb.bin`도 필요합니다.
    - **CIA로 만들 때는 `certs.bin`도 필요합니다.** 없으면 [certs.bin 추출](util-certs.md) 화면으로 넘어갑니다.
    - ZCCI로 만들 때는 [설정 › 압축](settings.md#압축)의 ZCCI 방식을 씁니다.

=== "Wii U"

    - `keys.txt`는 원본이 WUD·WUX일 때만 필요합니다.
    - 결과는 `타이틀명 [WUP]` · `타이틀명 [로딘]` 폴더, 또는 `타이틀명.wua` 파일로 만들어집니다.

=== "CD 이미지"

    - MDS·CCD를 넣으면 트랙 수를 확인합니다. 멀티 트랙이면 단일 ISO로 담을 수 없어 BIN+CUE만 고를 수 있습니다.
    - MDF·IMG·SUB 같은 짝 파일이 같은 폴더에 있어야 합니다.

=== "PS"

    - PBP는 항상 CUE+BIN으로만 풀립니다. PBP의 디스크 ID로 내장 데이터베이스를 찾아 타이틀명과 아이콘을 보여 줍니다(표시용).
    - CSO ↔ ZSO는 ISO로 완전히 풀지 않고 바로 바꿉니다.

목록에 넣을 때 타이틀 정보를 읽지 못해도(키파일이 없는 경우 등) 줄은 그대로 남고 변환 시도도 막지 않습니다.
