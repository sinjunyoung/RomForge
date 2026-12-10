# PSP › PBP 언팩

<p class="lead">PBP(EBOOT)를 원래의 BIN + CUE로 되돌립니다. 패킹한 뒤 원본을 지웠을 때 씁니다.</p>

<div class="spec">
<span>입력 <b>PBP</b></span>
<span>출력 <b>BIN + CUE</b></span>
<span class="ok">키파일 <b>필요 없음</b></span>
</div>

<div class="shot"><img alt="PBP 언팩 화면" src="https://github.com/user-attachments/assets/d4f60b6c-2511-4be8-a328-27c2b39d1367"></div>

## 사용 순서

<div class="steps" markdown>

1. PBP 파일이나 폴더를 목록에 끌어다 놓습니다. 게임 ID와 아이콘이 표시되고, 알려진 게임은 제목도 나옵니다.
1. **시작**을 누릅니다. 결과는 각 PBP가 있는 폴더에 만들어집니다.

</div>

!!! tip "한글패치된 게임도 안전하게 복원"
    PSX2PSP, PsxPackagerGUI 같은 도구는 ISO9660 PVD의 Volume Space Size 값을 기준으로 잘라서 복원합니다. 한글패치로 원본보다 커진 게임은 이 방식에서 끝부분이 잘려 깨질 수 있는데, RomForge는 이 문제를 피하도록 복원합니다.
