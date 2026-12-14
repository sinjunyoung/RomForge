# 유틸 › 해시 계산

<p class="lead">파일의 해시를 한꺼번에 계산합니다. 덤프가 배포처에서 요구하는 원본과 같은지 확인할 때 씁니다.</p>

<div class="spec">
<span>대상 <b>모든 파일</b></span>
<span>방식 <b>CRC32 · MD5 · SHA-1 · SHA-256 · BLAKE3</b></span>
</div>

<div class="shot"><img alt="유틸 해시 계산 화면" src="https://github.com/user-attachments/assets/256f48db-5436-4264-8809-384fa4292536"></div>


## 사용 순서

<div class="steps" markdown>

1. 파일이나 폴더를 목록에 끌어다 놓습니다. 파일 종류는 상관없습니다.
1. 계산 방식(기본 MD5)과 표시할 대소문자를 고릅니다. 대소문자는 계산 후에도 바로 바뀝니다.
1. **시작**을 누릅니다. 줄의 복사 버튼으로 결과를 복사할 수 있습니다.

</div>

[패치 › 일반](patch-general.md#해시)의 **해시 계산** 버튼을 누르면 원본 파일이 이 화면으로 넘어옵니다. 패치 일반 화면에서는 CRC32, MD5, SHA-1이 원본을 넣자마자 자동으로 표시됩니다.
