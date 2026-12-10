---
title: RomForge
hide:
  - navigation
  - toc
---

<div class="rf-hero" markdown>

# RomForge

여러 콘솔의 게임 파일을 패치하고, 압축하고, 변환하고, 다시 꾸리는 Windows용 도구입니다. 설치 없이 실행 파일 하나로 시작할 수 있습니다.

<div class="rf-hero__tags">
<span>Switch</span><span>3DS</span><span>Wii U</span><span>Wii · GC</span><span>PS Vita</span><span>PSP · PS1</span><span>PS2 · 새턴 · DC</span><span>PC98</span>
</div>

[시작하기](installation.md){ .md-button .md-button--primary }
[릴리즈 받기 :fontawesome-brands-github:](https://github.com/sinjunyoung/RomForge/releases){ .md-button }

</div>

## 무엇을 할 수 있나요

<div class="grid cards" markdown>

-   :material-translate:{ .lg .middle } **한글패치 적용**

    ---

    IPS·BPS·Xdelta 같은 일반 패치부터 아케이드 롬셋 일괄 패치, PC98 HDI, 드림캐스트 DCP까지.

    [:octicons-arrow-right-24: 패치](patch-general.md)

-   :material-package-variant:{ .lg .middle } **압축 · 변환**

    ---

    CHD, RVZ, NSZ, ZCCI, CSO/ZSO 압축과 해제, 플랫폼별 포맷 변환을 한 목록에서 처리합니다.

    [:octicons-arrow-right-24: 변환](convert.md)

-   :material-hammer-wrench:{ .lg .middle } **리팩**

    ---

    게임을 풀어서 한글패치를 넣고 다시 만듭니다. 대부분 디스크에 풀지 않고 스트리밍으로 처리합니다.

    [:octicons-arrow-right-24: Switch 리팩](switch-unpack-repack.md)

-   :material-folder-search-outline:{ .lg .middle } **파일 뷰어**

    ---

    NSP, CIA, WUA, Wii 디스크, PSP ISO, Vita PKG 안을 탐색기처럼 열어보고 필요한 파일만 꺼냅니다.

    [:octicons-arrow-right-24: 파일 뷰어](file-browser.md)

-   :material-sd:{ .lg .middle } **설치 · 다운로드**

    ---

    3DS 게임을 PC에서 SD 카드로 바로 설치하고, PS Vita 게임과 한글패치를 받아 Vita3K나 실기에 설치합니다.

    [:octicons-arrow-right-24: 3DS 설치](3ds-pc-install.md)

-   :material-toolbox-outline:{ .lg .middle } **유틸리티**

    ---

    해시 계산, 티스토리 첨부파일 일괄 다운로드, certs.bin 추출, CUE 생성.

    [:octicons-arrow-right-24: 유틸리티](util-hash.md)

</div>

## 플랫폼별 기능

| 플랫폼 | 기능 |
|---|---|
| **Switch** | [리팩](switch-unpack-repack.md) · [병합](switch-merge.md) · [분리](switch-split.md) · [Lz4 압축](switch-lz4.md) · [버전 무시](switch-version-ignore.md) · [포맷 변환](switch-format.md) · [새턴 NSP 변환](switch-nsp-convert.md) · [파일명 변경](switch-rename.md) |
| **Wii U** | [리팩](wiiu-repack.md) · [포맷 변환](wiiu-format.md) |
| **Wii** | [리팩 (Riivolution)](wii-repack.md) |
| **3DS** | [리팩](3ds-merge.md) · [신규 게임 설치](3ds-pc-install.md) · [설치된 게임목록](3ds-extract.md) · [포맷 변환](3ds-format.md) · [복호화](3ds-decrypt.md) · [번들](3ds-bundle.md) · [트림](3ds-trim.md) |
| **PS Vita** | [패치](vita-patch.md) · [다운로드](vita-download.md) · [리팩](vita-repack.md) · [복호화](vita-decrypt.md) · [NoNpDrm 변환](vita-nonpdrm.md) |
| **PSP · PS1** | [PBP 패킹](psp-pbp-convert.md) · [PBP 언팩](psp-pbp-restore.md) · [포맷 변환](psp-format.md) |
| **공통** | [패치](patch-general.md) · [압축](compression.md) · [변환](convert.md) · [파일 뷰어](file-browser.md) · [설정](settings.md) |

!!! tip "화면마다 가이드가 들어 있습니다"
    프로그램 오른쪽 위 <span style="color:#d4a017;font-weight:800">?</span> 버튼을 누르면 지금 보고 있는 화면을 단계별로 짚어 주는 가이드가 시작됩니다. 이 매뉴얼은 가이드에서 다 담지 못한 동작 규칙과 주의할 점을 정리한 문서입니다.

!!! danger "키파일과 저작권"
    키파일은 콘솔 제조사의 저작물이라 RomForge에 포함되어 있지 않습니다. 본인이 소유한 기기에서 직접 추출한 키파일과, 직접 덤프한 게임만 사용하세요.
