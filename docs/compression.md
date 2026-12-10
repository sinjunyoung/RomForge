# 압축

<p class="lead">파일을 넣기만 하면 압축할지 풀지, 어떤 형식으로 바꿀지를 자동으로 정합니다. 원본은 압축하고, 압축된 파일은 원래대로 되돌립니다.</p>

<div class="spec">
<span>CHD · NSZ/XCZ · ZCCI · RVZ</span>
<span class="key">키파일 <b>Switch · 3DS만 필요</b></span>
</div>

<div class="shot"><img alt="압축 화면" src="https://github.com/user-attachments/assets/c53ab62e-bcfa-48e3-9361-1bb2e4449527"></div>

!!! tip "변환 탭과의 차이"
    [변환](convert.md) 탭은 이 탭이 하는 압축·해제를 모두 포함하고, 결과 형식을 파일마다 직접 고를 수 있습니다. 이 탭은 고를 것 없이 규칙대로 한 번에 처리하고 싶을 때 쓰면 됩니다.

## 처리 규칙

| 대상 | 압축 | 해제 |
|---|---|---|
| **CHDMAN** | ISO(표준) · CUE+BIN · GDI+BIN+RAW · CCD+IMG+SUB → CHD | CHD → ISO · CUE+BIN · GDI+BIN+RAW |
| **Switch** | NSP · XCI → NSZ · XCZ | NSZ · XCZ → NSP · XCI |
| **Azahar** | 3DS · CCI · CIA → ZCCI | ZCCI → CCI |
| **Dolphin** | ISO(GC/Wii) · GCM · WBFS · WIA · GCZ → RVZ | RVZ → ISO(GC/Wii) |

목록의 **변환** 열 배지(`ISO→CHD`, `NSP→NSZ` 등)에서 방향을 확인할 수 있습니다.

## 넣을 수 있는 파일

`.iso` `.cue` `.gdi` `.ccd` `.chd` `.nsp` `.nsz` `.xci` `.xcz` `.gcm` `.wbfs` `.gcz` `.wia` `.rvz` `.3ds` `.cci` `.cia` `.zcci`

- `.bin`과 `.img`는 단독으로 넣을 수 없습니다. BIN은 그 BIN을 가리키는 **CUE**를, IMG는 같은 폴더의 **CCD**를 넣으세요. 트랙 파일은 함께 찾아서 처리합니다.
- 형식은 확장자가 아니라 파일 헤더를 읽어서 확정합니다. 그래서 GC·Wii용 ISO와 CD용 ISO도 정확히 구분합니다.

## 형식별 동작

**CHD**
:   CCD는 chdman이 직접 다루지 못해서, 임시로 CUE+BIN을 만든 뒤 CHD로 압축하고 임시 파일은 지웁니다. 풀 때는 CHD 헤더에 기록된 원본 종류를 읽어 GD-ROM은 GDI, CD는 CUE+BIN, DVD·ISO는 ISO로 되돌립니다.

**Switch**
:   압축 레벨과 블록/블록리스 모드는 [설정 › 압축](settings.md#압축)을 따릅니다.

**Azahar (3DS)**
:   [설정 › 압축](settings.md#압축)의 ZCCI 방식(최고 속도 / 최대 압축률)을 따릅니다. ZCCI를 풀면 CCI가 되며, 업데이트·DLC용 CIA로 만든 ZCCI는 CCI로 되돌릴 수 없습니다(본편만 가능).

**Dolphin**
:   압축 레벨은 [설정 › 압축](settings.md#압축)을 따릅니다.

## 키파일

| 작업 | 키파일 |
|---|---|
| NSP · XCI ↔ NSZ · XCZ | `prod.keys` 필요 (압축·해제 모두) |
| CCI · CIA → ZCCI | 암호화된 파일이면 3DS 키파일 필요. CIA는 사실상 항상 필요 |
| ZCCI → CCI | 필요 없음 |
| CHD · RVZ | 필요 없음 |

## 출력

기본은 **원본과 같은 폴더**입니다. 화면의 **출력 폴더 변경**을 켜고 폴더를 지정하면 그 폴더에 저장하며, 처음 켤 때는 프로그램 폴더가 들어갑니다. 설정은 기억됩니다.
