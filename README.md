<div align="center">

<img src="Images/ProjectCover.png" alt="2D Combat Training Center 대표 이미지: 네온 훈련장과 프로젝트 로고" width="100%">

# 2D Combat Training Center

**공격을 읽고, 타이밍을 익히고, 다음 훈련에 도전하세요.**

<p>이동·회피와 여러 무기를 조합해 보스 패턴과 웨이브에 대응하는<br>Unity 기반 2D 전투 트레이닝 게임입니다.</p>

<p>
  <img src="https://img.shields.io/badge/Unity-6000.3.28f1-222222?style=flat-square&amp;logo=unity&amp;logoColor=white" alt="Unity 6000.3.28f1">
  <img src="https://img.shields.io/badge/Language-C%23-7356BF?style=flat-square" alt="C#">
  <img src="https://img.shields.io/badge/Genre-2D_Action-00B8CC?style=flat-square" alt="2D Action">
  <img src="https://img.shields.io/badge/Status-In_Development-EA4C89?style=flat-square" alt="개발 중">
</p>

<p><strong><a href="https://capable-shade-0e8.notion.site/2D-Combat-Training-Center-401f11a67c9c81659388e84c5944d0a3">프로젝트·설계 문서 ↗</a></strong> &nbsp; · &nbsp; <a href="#features">주요 기능</a> &nbsp; · &nbsp; <a href="#design">핵심 설계</a> &nbsp; · &nbsp; <a href="#ai-collaboration">AI 협업 방식</a></p>

</div>

## 게임 소개

플레이어는 이동·점프·대시와 여러 무기를 조합해 훈련 웨이브에 도전합니다. 적의 준비 동작과 공격 범위를 읽고 대응하며, 훈련이 끝나면 **피격 횟수와 소요 시간에 따른 등급·보상**을 확인합니다.

**훈련 선택 → 웨이브 전투 → 결과 평가 → 기록 저장 → 다음 도전**

| 프로젝트 | 내용 |
| --- | --- |
| 형태 | 개발 중인 개인 Unity 2D 전투·훈련 프로젝트 |
| 기준 환경 | Unity **6000.3.28f1** · **C#** |
| 공개 내용 | Unity 게임플레이 스크립트 · 대표 이미지·게임 캡처 |
| 상세 문서 | Notion 프로젝트·설계 문서 |

<a id="features"></a>

## 주요 기능

<table>
  <tr>
    <td width="33%" valign="top"><strong>이동과 회피</strong><br><br>이동·2단 점프·대시를 조합하고, 현재 상태에 맞는 행동을 실행합니다.</td>
    <td width="33%" valign="top"><strong>무기와 Gear</strong><br><br>무기 선택, 콤보·카운터·투사체와 Gear를 전투 흐름에 연결합니다.</td>
    <td width="33%" valign="top"><strong>적과 보스 패턴</strong><br><br>준비 동작과 공격 범위를 읽고 돌진·근접·레이저 등의 패턴에 대응합니다.</td>
  </tr>
  <tr>
    <td valign="top"><strong>웨이브와 훈련 평가</strong><br><br>웨이브를 진행하고 시간·피격 수·클리어 여부를 등급과 보상으로 정리합니다.</td>
    <td valign="top"><strong>방 전환과 기록</strong><br><br>훈련 진입·재도전·로비 복귀를 전환 연출로 연결하고 결과·재화를 저장합니다.</td>
    <td valign="top"><strong>전투 피드백</strong><br><br>애니메이션·사운드·카메라·화면 효과와 HUD로 공격·피격 상태를 전달합니다.</td>
  </tr>
</table>

Lobby의 손목 단말기 UI 시안은 홈에서 저장된 수료 비율·Gold를 보여 주고, 훈련 목표·적 도감·장비 교본·수신함을 통해 다음 도전에 필요한 정보를 모읍니다.

자율훈련장에서는 회복하는 Dummy를 자유롭게 타격하거나, 3초 준비 뒤 10초 전투 분석으로 무기·스킬별 피해와 DPS·기여도를 비교할 수 있습니다. 표적 수와 쉴드를 조절해 다음 훈련에 앞서 공격 조합을 연습합니다.

<details>
<summary><strong>보스 전투 화면 더 보기</strong></summary>

![보스 전투 화면: 플레이어 HP와 Gear, 보스 HP, 훈련 시간·피격 횟수·등급을 표시하는 HUD](Images/GameplayTraining.png)

기존 개발 캡처로, 전투 화면과 HUD의 구성을 보여줍니다. 촬영일은 기록되어 있지 않습니다.

</details>

<details>
<summary><strong>훈련 공간 화면 더 보기</strong></summary>

![플레이어와 오브젝트가 배치된 훈련 공간](Images/GameplayArena.png)

기존 개발 캡처로, 훈련 공간과 HUD의 구성을 보여줍니다. 촬영일은 기록되어 있지 않습니다.

</details>

<a id="design"></a>

## 핵심 설계

- **이동과 충돌** · 이동과 충돌 처리를 분리해 플레이어와 적이 같은 기준으로 벽과 발판에 반응합니다.
- **전투 패턴** · 준비 동작에서 공격을 예측하고, 회피와 반격의 타이밍을 익히도록 구성했습니다.
- **훈련과 기록** · 훈련 설정, 도전 중 진행 상태, 수료 결과를 구분해 재도전과 기록 저장을 연결합니다.

<a id="ai-collaboration"></a>

## AI 에이전트 협업 방식

이 프로젝트는 Codex와 Claude를 함께 사용해 개발합니다. 예를 들어 한 에이전트가 UI를, 다른 에이전트가 인게임 스킬을 동시에 맡을 수 있습니다. 두 에이전트가 서로의 작업을 덮어쓰지 않도록 **하네스 엔지니어링** 관점에서 작업 환경과 규칙을 정했습니다. 하네스는 모델을 제외한 지시 문서·작업 공간·검사·승인 절차를 뜻합니다.

| 원칙 | 내용 |
| --- | --- |
| 공통 규칙 | 두 에이전트가 함께 읽는 `AGENTS.md`를 단일 원본으로 둡니다. 여기에는 모든 작업에 공통인 필수 규칙과 작업별 상세 문서를 읽는 조건만 두고, 작업별 절차는 별도 문서에서 관리합니다. 서로 공유되지 않는 개인 메모리에만 규칙을 저장하지 않습니다. |
| 작업 격리 | **폴더 1개 = 에이전트 1개 = 브랜치 1개 = Unity Editor 1개.** 동시 작업은 `git worktree` 폴더로 나눕니다. |
| 담당 영역 | 어느 에이전트가 UI·인게임 스킬 등을 맡을지는 고정하지 않고, 작업마다 사용자가 정합니다. 메인 Scene·Player Prefab·입력 설정 같은 공유 파일은 사용자 승인 후 한쪽만 수정합니다. |
| 병합 | 경로를 지정해 스테이징하고, `main`은 merge로 받습니다. Scene·Prefab 충돌은 UnityYAMLMerge로 병합한 뒤 확인합니다. |
| 검증 | PR 전에 컴파일 오류 0개와 담당 기능의 Play 동작을 확인합니다. |

전체 규칙과 첫 적용 사례는 [Notion · AI 에이전트 병렬 작업 규칙](https://capable-shade-0e8.notion.site/40cf11a67c9c8199b57fee834027f5bc)에서 볼 수 있습니다.

## 환경과 공개 범위

**Unity 6000.3.28f1**을 기준으로 Input System, Cinemachine, Universal Render Pipeline, DOTween, TextMesh Pro를 참조합니다.

이 저장소는 **코드와 설계를 살펴보기 위한 공개 스크립트 저장소**입니다. 실행에 필요한 Scene·Prefab·ScriptableObject 인스턴스·외부 플러그인과 원본 게임 에셋은 전체 Unity 프로젝트에서 관리합니다. `Images/`에는 README 대표 이미지와 소개용으로 선별한 게임 캡처만 담았습니다.

---

<p align="center">
  <a href="https://capable-shade-0e8.notion.site/2D-Combat-Training-Center-401f11a67c9c81659388e84c5944d0a3">프로젝트·설계 문서</a>
</p>
