# Switch › Lz4 압축

<p class="lead">본편·최신 업데이트·DLC를 하나로 합치면서 romfs를 Lz4로 압축합니다. 에뮬레이터에서 그대로 읽을 수 있는 상태로 용량을 줄이는 기능입니다.</p>

<div class="spec">
<span>입력 <b>NSP · NSZ · XCI · XCZ</b></span>
<span>출력 <b>NSP · NSZ</b></span>
<span class="key">키파일 <b>prod.keys</b></span>
</div>

<div class="shot"><img alt="Lz4 압" src="https://github.com/user-attachments/assets/1b257e42-d7fe-4678-a724-0c61855edc4c"></div>

## 사용 순서

<div class="steps" markdown>

1. 게임 파일이나 폴더를 목록에 끌어다 놓습니다. 같은 게임의 본편·업데이트·DLC는 그룹으로 묶여 보입니다.
1. 목록에서 **예상 압축률**을 확인합니다. 용량 열에는 압축 후 예상 용량이 초록색으로 함께 표시됩니다.
1. **출력 포맷**과 **출력 폴더**를 정합니다. NSZ를 고르면 Lz4 압축 위에 NSZ 압축까지 합니다.
1. **시작**을 누릅니다. 끝나면 실제 압축률이 표시되고 출력 폴더가 열립니다.

</div>

## 알아둘 점

- 그룹마다 본편, **가장 높은 버전의 업데이트**, DLC가 하나로 합쳐집니다.
- 업데이트만 있고 본편이 없는 그룹은 건너뜁니다.
- Sparse 레이어가 있는 NCA는 목록에 추가되지 않습니다.
- 이미 완료된 항목은 다시 시작해도 건너뜁니다.
- 리팩하면서 romfs만 Lz4로 압축하고 싶다면 [리팩](switch-unpack-repack.md#lz4-열)의 Lz4 열을 쓰면 됩니다. [새턴 NSP 변환](switch-nsp-convert.md)에도 같은 옵션이 있습니다.
