# 설치와 키파일

<p class="lead">설치 과정은 없습니다. 받아서 압축을 풀고, 필요한 키파일만 옆에 두면 됩니다.</p>

## 받기

[릴리즈 페이지](https://github.com/sinjunyoung/RomForge/releases)에서 최신 버전을 받습니다. 릴리즈마다 두 가지 빌드가 올라옵니다.

| 빌드 | 구성 | 비고 |
|---|---|---|
| **DLLs** | 실행 파일과 DLL이 나뉘어 있음 | 백신 오진이 거의 없어 이쪽을 권장합니다 |
| **Single** | 실행 파일 하나 | 간편하지만 백신이 바이러스로 오진하는 경우가 있습니다 |

Single을 백신이 지우거나 막는다면 DLLs 빌드로 바꾸세요. 이후 버전은 프로그램을 켤 때 새 버전을 확인해 업데이트 창으로 알려 줍니다([설정 › 일반](settings.md#일반)에서 끌 수 있습니다).

## 키파일

암호화된 콘솔 파일을 다루는 기능은 해당 플랫폼의 키파일이 있어야 동작합니다. 키파일이 필요 없는 기능(일반 패치, CHD·RVZ 압축, PSP 등)은 키파일 없이 바로 쓸 수 있습니다.

| 플랫폼 | 파일 | 필요한 경우 |
|---|---|---|
| Switch | `prod.keys` | Switch 관련 기능 전부 |
| 3DS | `aes_keys.txt` · `boot9.bin` · `seeddb.bin` | 암호화된 3DS 타이틀을 다룰 때. `seeddb.bin`은 일부 타이틀만 사용 |
| 3DS | `certs.bin` | CIA를 새로 만들 때만 |
| 3DS | `movable.sed` | SD 카드 설치·추출 기능만 |
| Wii U | `keys.txt` | 원본이 WUD·WUX일 때만 |
| PS Vita | `work.bin` · `*.rif` · zRIF 문자열 | PKG를 복호화할 때. 파일마다 따로 지정 ([리팩](vita-repack.md) 참고) |

### 두는 위치

기본적으로 **RomForge 실행 파일과 같은 폴더**에서 같은 이름의 파일을 찾습니다. 파일 이름은 표와 정확히 같아야 하며 `prod.keys.txt`처럼 확장자가 붙으면 인식되지 않습니다.

다른 폴더에 있는 키파일을 쓰려면 [설정 › 키 파일](settings.md#키-파일)에서 경로를 지정하세요. 지정한 파일이 사라지면 자동으로 실행 파일 폴더의 파일을 대신 사용하고, 각 항목 옆에 현재 어느 파일을 쓰고 있는지 표시됩니다.

키파일이 없는 상태로 Switch·3DS·Wii U 탭을 열면 화면 위에 어떤 파일이 필요한지 안내가 뜹니다.

### certs.bin

따로 구할 필요가 없습니다. 갖고 있는 정식 CIA 파일 하나에서 뽑아낼 수 있습니다. CIA를 만드는 작업 중에 certs.bin이 없으면 화면이 [certs.bin 추출](util-certs.md)로 자동으로 넘어가니, 거기에 CIA 하나를 넣고 시작을 누른 뒤 다시 작업하면 됩니다.

### movable.sed

3DS 본체에서 GodMode9으로 꺼냅니다.

<div class="steps" markdown>

1. START를 누른 채 전원을 켜서 GodMode9을 실행합니다.
1. `SYSNAND CTRNAND › private › movable.sed`를 선택합니다.
1. 맨 아래 **Copy to 0:/gm9/out**을 실행합니다.

</div>

SD 카드 루트나 `gm9/out` 폴더에 있으면 SD 카드를 고를 때 자동으로 찾아 줍니다.

!!! danger "키파일은 직접 추출하세요"
    키파일은 각 제조사의 저작물입니다. RomForge는 키파일을 제공하지 않으며, 인터넷에서 받거나 다른 사람에게 배포하는 것은 법적인 문제가 될 수 있습니다.
