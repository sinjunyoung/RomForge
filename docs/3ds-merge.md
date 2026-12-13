# 3DS › 리팩

<p class="lead">게임에 한글패치를 넣어 에뮬레이터용 CCI, 실기용 CIA, Azahar용 ZCCI로 다시 만듭니다. 게임명과 배급사도 바꿀 수 있습니다.</p>

<div class="spec">
<span>입력 <b>3DS · CCI · ZCCI · CIA · BCCI · BCIA</b></span>
<span>출력 <b>CCI · CIA · ZCCI</b></span>
<span>패치 <b>폴더 · ZIP · 7Z</b></span>
<span class="key">키파일 <b>3DS 키파일 · CIA 출력 시 certs.bin</b></span>
</div>

<div class="shot"><img alt="3DS 리팩 화면" src="https://github.com/user-attachments/assets/7308389c-a0fe-4d2e-bd15-3b9c2bfd44f6"></div>

## 사용 순서

<div class="steps" markdown>

1. **롬파일** 칸에 게임을 놓습니다. ZCCI나 번들도 풀지 않고 그대로 넣으면 됩니다(번들은 안의 메인 파일을 씁니다). 아이콘, 이름, 배급사, 제품 코드, Title ID, 지역, 암호화 상태가 표시됩니다.
1. **한글패치** 칸에 패치 폴더나 ZIP·7Z를 놓습니다. 오른쪽에 패치 종류, 대상, 파일 수가 표시됩니다.
1. 필요하면 게임명과 배급사를 고칩니다(각 63자까지).
1. **출력 포맷**과 **작업 폴더**를 정하고 **언팩 + 리팩 (스트리밍 기반)**을 누릅니다.

</div>

암호화된 롬은 자동으로 복호화한 뒤 처리합니다. ZCCI 출력은 CCI를 만든 뒤 [설정 › 압축](settings.md#압축)의 ZCCI 방식으로 압축하고, 중간 CCI는 지웁니다.

## 패치 형식별 진행 방법

=== "LayeredFS (대부분)"

    `romfs`, `exefs` 폴더가 들어 있고 루트에 `code.ips`가 있을 수 있는 형식입니다. 대부분의 3DS 한글패치가 여기에 해당합니다. 이 탭에서 그대로 진행하면 되고, `code.ips`도 자동으로 `exefs/code.bin`에 적용됩니다.

=== "통파일 xdelta"

    3DS·CCI·CIA 파일 전체를 대상으로 만든 xdelta 하나만 있는 경우입니다(예: 세계수의 미궁 X). 이 탭이 아니라 [패치 › 일반](patch-general.md)에서 진행하세요.

=== "내부 파일 xdelta"

    xdelta가 게임 안의 파일 하나를 대상으로 하는 경우입니다(예: 컬드셉트 리볼트). 대상 파일명을 알 수 있게 이름을 맞춰 두면 됩니다.

    ```text
    romfs/CULDCEPT.DAT.xdelta
    ```

    `패치할 파일명.xdelta` 형식이면 대상을 찾아 적용합니다. 폴더 대신 ZIP으로 묶어도 됩니다. 적용되면 로그에 `romfs 패치 적용 완료: 1개 파일`처럼 남습니다.

## 세 가지 실행 버튼

| 버튼 | 동작 | 패치 · 이름 변경 |
|---|---|---|
| **언팩** | 게임을 작업 폴더의 `unpacked`에 풉니다. | 적용 안 함 |
| **리팩 (폴더 기반)** | `unpacked` 내용으로 만듭니다. 게임을 지정하지 않아도 됩니다. | 적용 |
| **언팩 + 리팩 (스트리밍 기반)** | 디스크에 풀지 않고 원본에서 바로 만듭니다. 가장 빠릅니다. | 적용 |

- `unpacked`가 이미 있으면 언팩 전에 지울지 묻습니다.
- 게임을 지정하지 않아도 작업 폴더에 `unpacked`가 있으면 그 게임 정보가 표시됩니다.
- 패치 대상이 게임과 맞지 않으면 시작할 때 오류가 납니다.
- 취소하거나 실패하면 만들던 결과 파일(ZCCI라면 중간 CCI까지)을 지웁니다.
