<div align="center">

<img src="Images/ProjectCover.png" alt="2D Combat Training Center 로비의 훈련 프로그램과 점검표" width="100%">

# 2D Combat Training Center

**해머·라이플·소드·레일건으로 서로 다른 전투 리듬을 익힙니다.**

<p>공통 이동·충돌과 전투 피드백 위에 무장별 전투와 던전형 훈련을 쌓은<br>Unity 6 기반 1인 개발 2D 액션 프로젝트입니다.</p>

<p>
  <img src="https://img.shields.io/badge/Unity-6000.3.28f1-222222?style=flat-square&amp;logo=unity&amp;logoColor=white" alt="Unity 6000.3.28f1">
  <img src="https://img.shields.io/badge/Language-C%23-7356BF?style=flat-square" alt="C#">
  <img src="https://img.shields.io/badge/Genre-2D_Action-00B8CC?style=flat-square" alt="2D Action">
  <img src="https://img.shields.io/badge/Status-In_Development-EA4C89?style=flat-square" alt="개발 중">
</p>

<p><strong><a href="https://capable-shade-0e8.notion.site/2D-Combat-Training-Center-401f11a67c9c81659388e84c5944d0a3">프로젝트·설계 문서 ↗</a></strong> &nbsp; · &nbsp; <a href="#features">주요 기능</a> &nbsp; · &nbsp; <a href="#design">핵심 설계</a> &nbsp; · &nbsp; <a href="#ai-collaboration">AI 협업 방식</a></p>

</div>

## 게임 소개

플레이어는 로비에서 무장과 훈련을 준비하고, 기본 조작 실습에서 절차적 던전·연구소 방어·보스전으로 나아갑니다. 훈련을 마치면 **성적과 수료 기록**을 확인하고 다음 과정과 로비 시설을 엽니다.

**로비 준비 → 실습·던전 전투 → 수료 기록과 보상 → 다음 도전**

| 프로젝트 | 내용 |
| --- | --- |
| 형태 | 개발 중인 1인 Unity 2D 액션·훈련·던전 프로젝트 |
| 기준 환경 | Unity **6000.3.28f1** · **C#** |
| 공개 내용 | Unity 게임플레이 스크립트 · 대표 이미지·게임 캡처 |
| 상세 문서 | Notion 제작 과정 · 에디터 도구 · AI 워크플로우 |

<a id="features"></a>

## 주요 기능

<table>
  <tr>
    <td width="33%" valign="top"><strong>이동과 회피</strong><br><br>이동·2단 점프·대시를 조합하고, 현재 상태에 맞는 행동을 실행합니다.</td>
    <td width="33%" valign="top"><strong>4종 무장과 Gear</strong><br><br>해머의 근접 반격, 라이플의 기동 사격, 소드의 빠른 참격, 레일건의 관통 사격을 조합합니다.</td>
    <td width="33%" valign="top"><strong>적과 보스 패턴</strong><br><br>준비 동작과 공격 범위를 읽고 돌진·근접·레이저 등의 패턴에 대응합니다.</td>
  </tr>
  <tr>
    <td valign="top"><strong>훈련과 던전</strong><br><br>실습, 절차적 던전 탐색, 서버 방어와 결투를 진행하고 결과를 평가합니다.</td>
    <td valign="top"><strong>방 전환과 기록</strong><br><br>훈련 진입·재도전·로비 복귀를 전환 연출로 연결하고 결과·재화를 저장합니다.</td>
    <td valign="top"><strong>전투 피드백</strong><br><br>애니메이션·사운드·카메라·화면 효과와 HUD로 공격·피격 상태를 전달합니다.</td>
  </tr>
</table>

로비 단말기는 훈련 안내와 수료 기록을 모으고, 던전의 현장 단말기는 미니맵과 현재 목표를 보여 줍니다.

자율훈련장에서는 회복하는 Dummy를 자유롭게 타격하거나, 3초 준비 뒤 10초 전투 분석으로 무기·스킬별 피해와 DPS·기여도를 비교할 수 있습니다. 표적 수와 쉴드를 조절해 다음 훈련에 앞서 공격 조합을 연습합니다.

<details>
<summary><strong>보스 전투 화면 더 보기</strong></summary>

![Pioneer 보스전: 플레이어의 공중 사격과 보스 체력 바](Images/GameplayTraining.png)

포트폴리오 인게임 캡처 · Pioneer 보스 결투

</details>

<details>
<summary><strong>훈련 공간 화면 더 보기</strong></summary>

![연구소 서버 방어전에서 원격 레이저포를 조작하는 화면](Images/GameplayArena.png)

포트폴리오 인게임 캡처 · 연구소 서버 방어와 원격 포탑

</details>

<a id="design"></a>

## 핵심 설계

- **공통 이동·충돌** · 플레이어·적·발사체가 공유하는 충돌 경로를 직접 구현했습니다.
- **전투 감각** · 공격 동작과 피드백 설정을 분리해 무장별 타격 효과와 카메라 반응을 반복 조정합니다.
- **콘텐츠 제작** · 적 밸런스, 웨이브 배치, 방 템플릿을 에디터 도구에서 저장하고 실제 플레이로 확인합니다.

<a id="ai-collaboration"></a>

## AI 에이전트 협업 방식

공통 물리와 전투 피드백을 직접 만든 뒤, Orca에서 Codex·Claude Code·Antigravity를 작업별로 운용하며 콘텐츠와 제작 도구를 확장했습니다. 개발자가 목표·작업 범위·완료 기준을 정하고, 실제 플레이와 변경 범위를 검토합니다.

| 원칙 | 내용 |
| --- | --- |
| 공통 규칙 | 모든 에이전트가 읽는 `AGENTS.md`를 단일 원본으로 둡니다. 여기에는 모든 작업에 공통인 필수 규칙과 작업별 상세 문서를 읽는 조건만 두고, 작업별 절차는 별도 문서에서 관리합니다. 서로 공유되지 않는 개인 메모리에만 규칙을 저장하지 않습니다. |
| 작업 격리 | **폴더 1개 = 에이전트 1개 = 브랜치 1개 = Unity Editor 1개.** 동시 작업은 `git worktree` 폴더로 나눕니다. |
| 담당 영역 | 어느 에이전트가 UI·인게임 스킬 등을 맡을지는 고정하지 않고, 작업마다 사용자가 정합니다. 메인 Scene·Player Prefab·입력 설정 같은 공유 파일은 사용자 승인 후 한쪽만 수정합니다. |
| 병합 | 경로를 지정해 스테이징하고, `main`은 merge로 받습니다. Scene·Prefab 충돌은 UnityYAMLMerge로 병합한 뒤 확인합니다. |
| 검증 | PR 전에 컴파일 오류 0개와 담당 기능의 Play 동작을 확인합니다. |

전체 규칙과 첫 적용 사례는 [Notion · AI 에이전트 워크플로우](https://capable-shade-0e8.notion.site/40cf11a67c9c8199b57fee834027f5bc)에서 볼 수 있습니다.

## 환경과 공개 범위

**Unity 6000.3.28f1**을 기준으로 Input System, Cinemachine, Universal Render Pipeline, DOTween, TextMesh Pro를 참조합니다.

이 저장소는 **코드와 설계를 살펴보기 위한 공개 스크립트 저장소**입니다. 실행에 필요한 Scene·Prefab·ScriptableObject 인스턴스·외부 플러그인과 원본 게임 에셋은 전체 Unity 프로젝트에서 관리합니다. `Images/`에는 README 대표 이미지와 소개용으로 선별한 게임 캡처만 담았습니다.

---

<p align="center">
  <a href="https://capable-shade-0e8.notion.site/2D-Combat-Training-Center-401f11a67c9c81659388e84c5944d0a3">프로젝트·설계 문서</a>
</p>
