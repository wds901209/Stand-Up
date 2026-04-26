# Stand Up — 系統分析文件 (SA Document)

**版本：** 1.0.0  
**撰寫日期：** 2026-04-26  
**作者：** 資深軟體架構師  
**專案定位：** Windows 桌面應用程式，強制工程師定時起身進行深蹲運動

---

## 目錄

1. [專案概述](#1-專案概述)
2. [功能需求](#2-功能需求-functional-requirements)
3. [非功能需求](#3-非功能需求-non-functional-requirements)
4. [系統架構](#4-系統架構)
5. [資料庫 Schema 設計](#5-資料庫-schema-設計)
6. [關鍵技術挑戰說明](#6-關鍵技術挑戰說明)
7. [模組介面定義](#7-模組介面定義)
8. [錯誤處理策略](#8-錯誤處理策略)
9. [部署與安裝需求](#9-部署與安裝需求)

---

## 1. 專案概述

### 1.1 背景與動機

現代軟體工程師長時間坐在電腦前工作，久坐不動已被醫學研究證實會引發脊椎、心血管等健康問題。現有的提醒工具（如桌面通知）容易被忽略，缺乏強制執行的機制。

**Stand Up** 旨在透過強制性全螢幕遮罩 + AI 影像辨識驗證的方式，確保用戶每隔固定時間真正起身活動，而非僅點擊「忽略」後繼續工作。

### 1.2 技術棧

| 層級 | 技術選型 | 說明 |
|------|----------|------|
| 開發語言 | C# 12 | 主要開發語言 |
| UI 框架 | WPF (.NET 8) | Windows 桌面 UI |
| 影像辨識 | Emgu CV 4.x (OpenCV 封裝) | Webcam 擷取與動作偵測 |
| 資料庫 | SQLite + Entity Framework Core 8 | 本地資料持久化 |
| 系統整合 | Windows API (P/Invoke) | 全域鍵盤 Hook、視窗置頂 |
| 依賴注入 | Microsoft.Extensions.DependencyInjection | 服務層解耦 |
| 排程 | System.Timers.Timer | 計時器邏輯 |

### 1.3 目標使用者

- Windows 10/11 桌面環境的軟體工程師
- 需要內建 Webcam 或外接 USB 攝影機

---

## 2. 功能需求 (Functional Requirements)

### 2.1 計時器邏輯 (Timer Logic)

#### FR-01：工作計時啟動

- 程式啟動後，系統托盤圖示出現，計時器開始倒數
- 預設工作時長：**50 分鐘**（可於設定頁面調整，範圍：10～120 分鐘）
- 計時器在系統休眠時**暫停**，喚醒後繼續倒數（監聽 `SystemEvents.PowerModeChanged`）

#### FR-02：計時器狀態管理

```
[閒置] ──啟動── [計時中] ──時間到── [觸發鎖定] ──完成深蹲── [休息倒數] ──結束── [計時中]
                    │                                                              ↑
                    └──────────────────── 暫停/繼續 ────────────────────────────┘
```

- **計時中**：系統托盤顯示剩餘時間（格式：`Stand Up [42:30]`）
- **觸發鎖定**：立即彈出全螢幕鎖定視窗
- **休息倒數**：完成深蹲後給予 5 分鐘休息提示（可設定），之後重新計時

#### FR-03：手動控制

| 操作 | 說明 |
|------|------|
| 暫停計時 | 右鍵托盤圖示 → 暫停（最多暫停 2 次/天，防止濫用） |
| 重置計時 | 右鍵托盤圖示 → 重置（計入「跳過」紀錄） |
| 開啟設定 | 右鍵托盤圖示 → 設定 |
| 結束程式 | 右鍵托盤圖示 → 結束（需輸入 4 位數 PIN 確認） |

---

### 2.2 全螢幕鎖定機制 (Fullscreen Lock)

#### FR-04：鎖定視窗觸發

- 計時結束時，立即建立覆蓋所有螢幕的鎖定視窗（支援多螢幕環境）
- 視窗屬性：
  - `WindowStyle = None`（無標題列）
  - `WindowState = Maximized`
  - `Topmost = true`
  - `ShowInTaskbar = false`
  - 背景：半透明黑色遮罩（Opacity 0.92）

#### FR-05：多螢幕支援

- 偵測所有連接的螢幕（`System.Windows.Forms.Screen.AllScreens`）
- 在**每一個螢幕**上建立獨立的遮罩視窗，防止用戶切換到其他螢幕繼續工作
- 主視窗（含攝影機與深蹲計數）顯示在**主螢幕**

#### FR-06：鎖定視窗 UI 元素

```
┌─────────────────────────────────────────────────────────┐
│                                                         │
│              Stand Up! 請完成 5 次深蹲                   │
│                                                         │
│  ┌─────────────────────────────────────────────────┐   │
│  │                                                 │   │
│  │              [ Webcam 即時畫面 ]                │   │
│  │          (含骨架/輪廓覆蓋標示)                   │   │
│  │                                                 │   │
│  └─────────────────────────────────────────────────┘   │
│                                                         │
│       深蹲進度：● ● ○ ○ ○   (已完成 2/5)               │
│                                                         │
│       偵測狀態：[ 請緩慢完成深蹲動作 ]                   │
│                                                         │
│  ※ 完成所有深蹲後視窗將自動解除                          │
└─────────────────────────────────────────────────────────┘
```

---

### 2.3 影像辨識深蹲偵測邏輯 (Squat Detection)

#### FR-07：攝影機初始化

- 程式啟動時**預先初始化** Webcam（`VideoCapture`），在後台保持連線
- 若無攝影機裝置，進入「文字確認模式」（降級策略，見 FR-10）
- 支援選擇攝影機裝置索引（設定頁面）

#### FR-08：輕量深蹲偵測演算法

本系統採用**基於前景偵測的重心 Y 座標追蹤**方案，無需複雜骨架模型，CPU 佔用極低。

**演算法步驟：**

```
Step 1: 背景建模
  └─ 使用 MOG2 (Mixture of Gaussians) 建立背景模型
  └─ 前景遮罩 = BackgroundSubtractorMOG2.Apply(frame)

Step 2: 人體輪廓偵測
  └─ 對前景遮罩進行形態學處理（膨脹 + 腐蝕去雜訊）
  └─ FindContours() 找出最大輪廓（即人體）
  └─ 計算最大輪廓的 BoundingRect

Step 3: 重心 Y 座標計算
  └─ centroidY = BoundingRect.Y + BoundingRect.Height / 2
  └─ 正規化：normalizedY = centroidY / frameHeight  (範圍 0.0 ~ 1.0)

Step 4: 深蹲狀態機
  └─ 站立狀態：normalizedY < 閾值_站立 (預設 0.45)
  └─ 蹲下狀態：normalizedY > 閾值_蹲下 (預設 0.60)
  └─ 一次有效深蹲 = 從「站立」→「蹲下」→「站立」的完整循環
```

**深蹲狀態機圖：**

```
           normalizedY < 0.45          normalizedY > 0.60
[STANDING] ──────────────────── wait ──────────────────── [SQUATTING]
    ↑                                                           │
    │              normalizedY < 0.45                          │
    └───────────── (計數 +1，觸發動畫) ────────────────────────┘
```

#### FR-09：偵測防呆機制

- **最短深蹲時間**：蹲下狀態需持續 ≥ 0.5 秒才算有效（防止快速晃動觸發）
- **最短動作間隔**：兩次深蹲之間需間隔 ≥ 1.0 秒
- **畫面品質檢查**：若畫面亮度過低（`mean(frame) < 30`）顯示警告「光線不足，請調整環境光源」
- **無人偵測**：若連續 5 秒未偵測到人體輪廓，顯示「請站在鏡頭前方」

#### FR-10：降級策略（無攝影機）

- 若無法取得攝影機，改為顯示「請輸入確認碼」
- 確認碼從 App 設定的 PIN 碼產生，防止直接跳過

---

### 2.4 歷史紀錄與統計 (History & Statistics)

#### FR-11：每日完成紀錄

每次完成（或跳過）深蹲後，寫入紀錄，包含：
- 觸發時間
- 完成時間
- 深蹲次數（完成數 / 要求數）
- 完成方式（`Completed` / `Skipped` / `PinOverride`）

#### FR-12：統計儀表板

右鍵托盤 → 統計，顯示：

| 統計項目 | 說明 |
|----------|------|
| 今日完成次數 | 今天成功完成的深蹲組數 |
| 本週完成率 | 完成組數 / 觸發組數 × 100% |
| 連續天數 | 連續每天至少完成 1 組的天數 |
| 總深蹲次數 | 累計完成的深蹲動作總次數 |

---

## 3. 非功能需求 (Non-Functional Requirements)

### 3.1 安全性 (Security)

#### NFR-01：防止 Alt+F4 關閉

- 攔截 `WM_SYSCOMMAND` 中的 `SC_CLOSE (0xF060)` 訊息
- 在 WPF 視窗中覆寫 `OnSourceInitialized`，透過 `HwndSource.AddHook` 安裝訊息鉤子：

```csharp
private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
{
    const int WM_SYSCOMMAND = 0x0112;
    const int SC_CLOSE = 0xF060;
    if (msg == WM_SYSCOMMAND && (wParam.ToInt32() & 0xFFF0) == SC_CLOSE)
    {
        handled = true; // 吞掉關閉訊息
    }
    return IntPtr.Zero;
}
```

#### NFR-02：攔截系統組合鍵（全域鍵盤 Hook）

透過 `SetWindowsHookEx(WH_KEYBOARD_LL)` 安裝低階鍵盤鉤子，在鎖定期間攔截以下按鍵：

| 組合鍵 | 說明 |
|--------|------|
| `Alt + F4` | 關閉視窗 |
| `Win + D` | 顯示桌面 |
| `Win + M` | 最小化所有視窗 |
| `Alt + Tab` | 切換應用程式 |
| `Ctrl + Alt + Del` | 系統安全畫面（此項由 Windows 保護，**無法攔截**，屬已知限制） |
| `Win + L` | 鎖定螢幕（同上，無法攔截） |

> **設計決策**：`Ctrl + Alt + Del` 與 `Win + L` 屬於 Windows 安全機制，任何應用程式均無法攔截，此為已知且接受的限制。若用戶透過這兩個途徑離開，系統**不會**計入完成紀錄。

#### NFR-03：結束程式需 PIN 驗證

- 用戶首次設定時建立 4～8 位數 PIN（儲存為 SHA-256 Hash）
- 透過托盤選單結束程式時，必須輸入正確 PIN
- PIN 錯誤 3 次後鎖定 10 分鐘

#### NFR-04：防工作管理員強制終止（軟性防護）

- 此為軟性防護，無法 100% 阻止（Windows 不允許應用程式阻止 TaskManager kill）
- 緩解策略：程式結束時（`Application.Exit` 事件），若計時器正在鎖定中，**不紀錄為完成**，下次啟動時提示「上次未完成深蹲」

---

### 3.2 效能 (Performance)

#### NFR-05：影像辨識 CPU 佔用控制

| 狀態 | 攝影機 | 辨識頻率 | 目標 CPU |
|------|--------|----------|----------|
| 計時中（非鎖定） | 關閉 | N/A | < 0.5% |
| 鎖定視窗啟動 | 開啟 | 10 FPS | < 15% |
| 深蹲偵測進行中 | 開啟 | 15 FPS | < 20% |

- 使用獨立的背景執行緒（`Task.Run`）處理影像，避免阻塞 UI 執行緒
- 影像解析度限制為 **640×480**（足夠深蹲偵測，降低運算量）
- 使用 `System.Threading.Timer`（非 `DispatcherTimer`）進行非 UI 計時

#### NFR-06：記憶體使用

- 程式常駐記憶體目標：< **80 MB**（計時中，攝影機關閉）
- 鎖定視窗啟動時：< **150 MB**（含 Emgu CV 影像緩衝）
- 每次偵測後主動呼叫 `GC.Collect()` 釋放 OpenCV Mat 物件（Emgu CV 非完全受控）

#### NFR-07：啟動時間

- 冷啟動（含 EF Core 初始化）目標：< **3 秒**
- 鎖定視窗彈出延遲（計時到 → 視窗顯示）：< **500 ms**

---

### 3.3 可用性 (Usability)

#### NFR-08：系統托盤常駐

- 程式以系統托盤形式運行，不顯示主視窗
- 托盤圖示顯示剩餘時間倒數
- 支援 Windows 啟動自動執行（Registry `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）

#### NFR-09：無障礙提示

- 鎖定視窗的說明文字大小 ≥ 20pt，確保在高 DPI 螢幕下清晰可見
- 偵測狀態文字使用高對比色（白字黑底）

---

## 4. 系統架構

### 4.1 分層架構圖

```
┌─────────────────────────────────────────────────────────────────┐
│                        Presentation Layer (WPF)                 │
│                                                                 │
│  ┌──────────────┐  ┌──────────────────┐  ┌──────────────────┐  │
│  │  TrayIcon    │  │  LockScreenWindow│  │  SettingsWindow  │  │
│  │  (NotifyIcon)│  │  (Fullscreen UI) │  │  StatsWindow     │  │
│  └──────┬───────┘  └────────┬─────────┘  └────────┬─────────┘  │
└─────────┼────────────────────┼─────────────────────┼────────────┘
          │                    │                     │
          └────────────────────┼─────────────────────┘
                               │ (MVVM + Event)
┌──────────────────────────────▼──────────────────────────────────┐
│                       Application / Service Layer                │
│                                                                 │
│  ┌─────────────────┐  ┌──────────────────┐  ┌───────────────┐  │
│  │  TimerService   │  │  LockService     │  │  HookService  │  │
│  │  - 計時邏輯      │  │  - 視窗管理      │  │  - 鍵盤攔截    │  │
│  │  - 狀態機       │  │  - 多螢幕處理    │  │  - 系統鍵攔截  │  │
│  └────────┬────────┘  └───────┬──────────┘  └───────┬───────┘  │
│           │                   │                     │          │
│  ┌────────▼────────────────────▼─────────────────────▼───────┐  │
│  │                    EventAggregator                        │  │
│  │              (鬆耦合的事件發布/訂閱中心)                    │  │
│  └───────────────────────────────────────────────────────────┘  │
└────────────────────────┬────────────────────────────────────────┘
                         │
         ┌───────────────┴───────────────┐
         │                               │
┌────────▼────────┐             ┌────────▼────────────────────────┐
│   AI Vision     │             │          Data Layer              │
│   Module        │             │                                  │
│                 │             │  ┌──────────────────────────┐    │
│  ┌───────────┐  │             │  │   AppDbContext (EF Core)  │    │
│  │  VideoCapture│ │           │  │   SQLite Database        │    │
│  │  (EmguCV) │  │             │  └──────────────────────────┘    │
│  └─────┬─────┘  │             │                                  │
│        │        │             │  ┌──────────┐  ┌─────────────┐  │
│  ┌─────▼─────┐  │             │  │UserConfig│  │SessionRecord│  │
│  │SquatDetector│ │            │  │Repository│  │Repository   │  │
│  │(MOG2+輪廓)│  │             │  └──────────┘  └─────────────┘  │
│  └───────────┘  │             └──────────────────────────────────┘
└─────────────────┘
```

### 4.2 核心服務互動時序圖

```
App啟動          TimerService      LockService       VisionModule       Database
   │                  │                │                   │                │
   │──Initialize──────►│                │                   │                │
   │                  │──LoadConfig────────────────────────────────────────►│
   │                  │◄───────────────────────────────────────────────────│
   │                  │──StartTimer──►│                   │                │
   │                  │               │                   │                │
   │            [50分鐘後]             │                   │                │
   │                  │──TriggerLock─►│                   │                │
   │                  │               │──ShowLockWindows──►│                │
   │                  │               │                   │──Init Camera   │
   │                  │               │◄──CameraReady─────│                │
   │                  │               │──StartDetection──►│                │
   │                  │               │                   │                │
   │                  │    [偵測深蹲循環]                   │                │
   │                  │               │◄──SquatDetected(1)─│                │
   │                  │               │◄──SquatDetected(2)─│                │
   │                  │               │◄──SquatDetected(5)─│                │
   │                  │               │──StopDetection───►│                │
   │                  │               │                   │──Release Camera│
   │                  │               │──SaveRecord────────────────────────►│
   │                  │               │──UnlockWindows    │                │
   │                  │◄──LockReleased─│                   │                │
   │                  │──RestartTimer─►│                   │                │
```

### 4.3 專案資料夾結構

```
StandUp/
├── StandUp.sln
├── src/
│   ├── StandUp.App/                    # WPF 主專案
│   │   ├── App.xaml / App.xaml.cs
│   │   ├── Views/
│   │   │   ├── LockScreenWindow.xaml
│   │   │   ├── OverlayWindow.xaml      # 非主螢幕的黑色遮罩
│   │   │   ├── SettingsWindow.xaml
│   │   │   └── StatsWindow.xaml
│   │   ├── ViewModels/
│   │   │   ├── LockScreenViewModel.cs
│   │   │   ├── SettingsViewModel.cs
│   │   │   └── StatsViewModel.cs
│   │   └── Resources/
│   │       ├── Icons/
│   │       └── Styles/
│   │
│   ├── StandUp.Core/                   # 核心業務邏輯
│   │   ├── Services/
│   │   │   ├── TimerService.cs
│   │   │   ├── LockService.cs
│   │   │   ├── HookService.cs
│   │   │   └── PinService.cs
│   │   ├── Events/
│   │   │   ├── TimerElapsedEvent.cs
│   │   │   └── SquatCompletedEvent.cs
│   │   └── Interfaces/
│   │       ├── ITimerService.cs
│   │       ├── ILockService.cs
│   │       └── ISquatDetector.cs
│   │
│   ├── StandUp.Vision/                 # AI 影像模組
│   │   ├── SquatDetector.cs
│   │   ├── CameraService.cs
│   │   └── Models/
│   │       └── SquatState.cs
│   │
│   └── StandUp.Data/                   # 資料存取層
│       ├── AppDbContext.cs
│       ├── Migrations/
│       ├── Entities/
│       │   ├── UserConfig.cs
│       │   └── SessionRecord.cs
│       └── Repositories/
│           ├── UserConfigRepository.cs
│           └── SessionRecordRepository.cs
│
└── tests/
    ├── StandUp.Core.Tests/
    └── StandUp.Vision.Tests/
```

---

## 5. 資料庫 Schema 設計

### 5.1 Entity 定義

#### Table: `UserConfigs`

儲存使用者設定（全域唯一一筆）。

```sql
CREATE TABLE UserConfigs (
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    WorkDurationMin INTEGER NOT NULL DEFAULT 50,     -- 工作時長（分鐘）
    SquatCount      INTEGER NOT NULL DEFAULT 5,      -- 每次需完成的深蹲次數
    RestDurationMin INTEGER NOT NULL DEFAULT 5,      -- 休息時長（分鐘）
    PinHash         TEXT    NOT NULL,                -- PIN 的 SHA-256 Hash
    CameraIndex     INTEGER NOT NULL DEFAULT 0,      -- 攝影機裝置索引
    StandUpThreshold REAL   NOT NULL DEFAULT 0.45,  -- 站立判定閾值
    SquatThreshold  REAL    NOT NULL DEFAULT 0.60,  -- 蹲下判定閾值
    AutoStart       INTEGER NOT NULL DEFAULT 1,      -- 開機自動啟動 (0/1)
    MaxPausePerDay  INTEGER NOT NULL DEFAULT 2,      -- 每日最大暫停次數
    CreatedAt       TEXT    NOT NULL,                -- ISO8601 格式
    UpdatedAt       TEXT    NOT NULL
);
```

#### Table: `SessionRecords`

每次計時器觸發的完成（或跳過）紀錄。

```sql
CREATE TABLE SessionRecords (
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    TriggerTime     TEXT    NOT NULL,   -- 觸發鎖定的時間（ISO8601）
    CompletedTime   TEXT,               -- 完成深蹲的時間（NULL 表示未完成）
    RequiredCount   INTEGER NOT NULL,   -- 要求完成的深蹲次數
    CompletedCount  INTEGER NOT NULL DEFAULT 0, -- 實際完成的次數
    Status          TEXT    NOT NULL,   -- 'Completed' | 'Skipped' | 'PinOverride' | 'Interrupted'
    DurationSec     INTEGER,            -- 完成所需秒數
    Note            TEXT                -- 備註（如：攝影機異常降級）
);
```

#### Table: `DailyStats`（View，非實體表）

```sql
CREATE VIEW DailyStats AS
SELECT
    DATE(TriggerTime)          AS Date,
    COUNT(*)                   AS TotalSessions,
    SUM(CASE WHEN Status = 'Completed' THEN 1 ELSE 0 END) AS CompletedSessions,
    SUM(CompletedCount)        AS TotalSquats,
    ROUND(
        CAST(SUM(CASE WHEN Status='Completed' THEN 1 ELSE 0 END) AS REAL)
        / COUNT(*) * 100, 1
    )                          AS CompletionRate
FROM SessionRecords
GROUP BY DATE(TriggerTime);
```

### 5.2 EF Core Entity 類別對應

```csharp
// StandUp.Data/Entities/UserConfig.cs
public class UserConfig
{
    public int Id { get; set; }
    public int WorkDurationMin { get; set; } = 50;
    public int SquatCount { get; set; } = 5;
    public int RestDurationMin { get; set; } = 5;
    public string PinHash { get; set; } = string.Empty;
    public int CameraIndex { get; set; } = 0;
    public double StandUpThreshold { get; set; } = 0.45;
    public double SquatThreshold { get; set; } = 0.60;
    public bool AutoStart { get; set; } = true;
    public int MaxPausePerDay { get; set; } = 2;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// StandUp.Data/Entities/SessionRecord.cs
public class SessionRecord
{
    public int Id { get; set; }
    public DateTime TriggerTime { get; set; }
    public DateTime? CompletedTime { get; set; }
    public int RequiredCount { get; set; }
    public int CompletedCount { get; set; }
    public SessionStatus Status { get; set; }
    public int? DurationSec { get; set; }
    public string? Note { get; set; }
}

public enum SessionStatus { Completed, Skipped, PinOverride, Interrupted }
```

### 5.3 DbContext 設定

```csharp
// StandUp.Data/AppDbContext.cs
public class AppDbContext : DbContext
{
    public DbSet<UserConfig> UserConfigs { get; set; }
    public DbSet<SessionRecord> SessionRecords { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StandUp", "standup.db");
        options.UseSqlite($"Data Source={dbPath}");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SessionRecord>()
            .Property(e => e.Status)
            .HasConversion<string>();
    }
}
```

---

## 6. 關鍵技術挑戰說明

### 6.1 在 C# 中實現 TopMost 並攔截系統組合鍵

#### 挑戰一：WPF 視窗置頂機制

WPF 的 `Topmost = true` 在大多數情況下有效，但某些系統視窗（如工作管理員）仍可置於其上。為增強置頂效果，搭配 Windows API：

```csharp
// 使用 Win32 API 強制置頂
[DllImport("user32.dll")]
private static extern bool SetWindowPos(
    IntPtr hWnd, IntPtr hWndInsertAfter,
    int X, int Y, int cx, int cy, uint uFlags);

private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
private const uint SWP_NOMOVE = 0x0002;
private const uint SWP_NOSIZE = 0x0001;

public void ForceTopmost(Window window)
{
    var hwnd = new WindowInteropHelper(window).Handle;
    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
}
```

額外設定定時器（每 500ms）重新呼叫 `SetWindowPos`，應對其他程式搶奪置頂的情況。

#### 挑戰二：低階鍵盤 Hook（WH_KEYBOARD_LL）

```csharp
// StandUp.Core/Services/HookService.cs
public class HookService : IDisposable
{
    private IntPtr _hookId = IntPtr.Zero;
    private bool _isLocked = false;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    private readonly LowLevelKeyboardProc _proc;

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn,
        IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode,
        IntPtr wParam, IntPtr lParam);

    private static readonly HashSet<int> BlockedKeysWhenLocked = new()
    {
        0x5B, // VK_LWIN
        0x5C, // VK_RWIN
        0x09, // VK_TAB (搭配 Alt)
    };

    public HookService()
    {
        _proc = HookCallback;
    }

    public void Install()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule!;
        _hookId = SetWindowsHookEx(13, _proc,  // 13 = WH_KEYBOARD_LL
            GetModuleHandle(curModule.ModuleName), 0);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (!_isLocked || nCode < 0)
            return CallNextHookEx(_hookId, nCode, wParam, lParam);

        const int WM_KEYDOWN = 0x0100;
        if (wParam == (IntPtr)WM_KEYDOWN)
        {
            var vkCode = Marshal.ReadInt32(lParam);
            // 攔截 Win 鍵
            if (BlockedKeysWhenLocked.Contains(vkCode))
                return (IntPtr)1; // 回傳非零值表示攔截，不傳遞給後續處理
        }
        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    public void SetLocked(bool locked) => _isLocked = locked;

    public void Dispose()
    {
        if (_hookId != IntPtr.Zero)
            UnhookWindowsHookEx(_hookId);
    }
}
```

> **注意**：`WH_KEYBOARD_LL` 需在具有訊息迴圈的執行緒安裝，WPF Application 的主執行緒符合此要求。此 Hook 為**應用程式層級**攔截，`Ctrl+Alt+Del` 由 Windows 安全核心處理，無法被攔截。

#### 挑戰三：WM_SYSCOMMAND 攔截（防 Alt+F4）

```csharp
// LockScreenWindow.xaml.cs
protected override void OnSourceInitialized(EventArgs e)
{
    base.OnSourceInitialized(e);
    var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
    source?.AddHook(WndProc);
}

private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
{
    const int WM_SYSCOMMAND = 0x0112;
    const int SC_CLOSE = 0xF060;
    const int SC_MINIMIZE = 0xF020;
    const int SC_MAXIMIZE = 0xF030;
    const int SC_RESTORE = 0xF120;

    if (msg == WM_SYSCOMMAND)
    {
        var command = wParam.ToInt32() & 0xFFF0;
        if (command is SC_CLOSE or SC_MINIMIZE or SC_MAXIMIZE or SC_RESTORE)
        {
            handled = true; // 吞掉，不執行預設行為
            return IntPtr.Zero;
        }
    }
    return IntPtr.Zero;
}
```

---

### 6.2 基於 Y 座標變化的輕量深蹲判定

#### 核心設計理念

深蹲的本質是人體重心在垂直方向的大幅位移。與其使用複雜的骨架估計（MediaPipe、OpenPose），本系統採用**前景輪廓重心追蹤**，優點是：

- 不需要 GPU
- CPU 佔用 < 15%
- 不依賴姿態模型檔案（減少安裝包體積）

#### 完整實作說明

```csharp
// StandUp.Vision/SquatDetector.cs
public class SquatDetector : ISquatDetector
{
    private readonly BackgroundSubtractorMOG2 _bgSubtractor;
    private SquatState _currentState = SquatState.Standing;
    private DateTime _squatStartTime;
    private DateTime _lastSquatTime = DateTime.MinValue;
    private int _completedCount = 0;

    private const double STAND_THRESHOLD = 0.45;  // 從 UserConfig 注入
    private const double SQUAT_THRESHOLD = 0.60;
    private const double MIN_SQUAT_DURATION_SEC = 0.5;
    private const double MIN_INTERVAL_SEC = 1.0;

    public SquatDetector()
    {
        // history=500: 背景模型學習幀數；varThreshold=16: 背景/前景判別閾值
        _bgSubtractor = new BackgroundSubtractorMOG2(500, 16, true);
    }

    public SquatDetectionResult ProcessFrame(Mat frame)
    {
        // Step 1: 縮放至 640x480 並轉灰階
        using var resized = new Mat();
        CvInvoke.Resize(frame, resized, new Size(640, 480));

        // Step 2: MOG2 前景偵測
        using var fgMask = new Mat();
        _bgSubtractor.Apply(resized, fgMask);

        // Step 3: 形態學處理（去除雜訊）
        using var kernel = CvInvoke.GetStructuringElement(
            ElementShape.Rectangle, new Size(5, 5), new Point(-1, -1));
        CvInvoke.MorphologyEx(fgMask, fgMask, MorphOp.Close, kernel,
            new Point(-1, -1), 2, BorderType.Default, new MCvScalar());

        // Step 4: 找最大輪廓
        using var contours = new VectorOfVectorOfPoint();
        CvInvoke.FindContours(fgMask, contours, null,
            RetrType.External, ChainApproxMethod.ChainApproxSimple);

        if (contours.Size == 0)
            return new SquatDetectionResult { HasPerson = false };

        // 取面積最大的輪廓（即人體）
        var largestContour = Enumerable.Range(0, contours.Size)
            .OrderByDescending(i => CvInvoke.ContourArea(contours[i]))
            .First();

        var boundingRect = CvInvoke.BoundingRectangle(contours[largestContour]);

        // 最小有效面積過濾（排除小型雜訊）
        if (boundingRect.Width * boundingRect.Height < 5000)
            return new SquatDetectionResult { HasPerson = false };

        // Step 5: 計算重心 Y 的正規化值
        double centroidY = boundingRect.Y + boundingRect.Height / 2.0;
        double normalizedY = centroidY / 480.0;

        // Step 6: 狀態機更新
        UpdateStateMachine(normalizedY);

        return new SquatDetectionResult
        {
            HasPerson = true,
            NormalizedY = normalizedY,
            CurrentState = _currentState,
            CompletedCount = _completedCount,
            BoundingRect = boundingRect
        };
    }

    private void UpdateStateMachine(double normalizedY)
    {
        var now = DateTime.UtcNow;

        switch (_currentState)
        {
            case SquatState.Standing:
                if (normalizedY > SQUAT_THRESHOLD)
                {
                    _currentState = SquatState.Squatting;
                    _squatStartTime = now;
                }
                break;

            case SquatState.Squatting:
                if (normalizedY < STAND_THRESHOLD)
                {
                    var squatDuration = (now - _squatStartTime).TotalSeconds;
                    var intervalSinceLastSquat = (now - _lastSquatTime).TotalSeconds;

                    if (squatDuration >= MIN_SQUAT_DURATION_SEC &&
                        intervalSinceLastSquat >= MIN_INTERVAL_SEC)
                    {
                        _completedCount++;
                        _lastSquatTime = now;
                        OnSquatCompleted?.Invoke(this, _completedCount);
                    }
                    _currentState = SquatState.Standing;
                }
                break;
        }
    }

    public event EventHandler<int>? OnSquatCompleted;

    public void Reset() => _completedCount = 0;
}
```

#### 閾值調整說明

深蹲閾值與用戶身高、攝影機擺放位置有關，因此設計為**可調整參數**（儲存於 `UserConfig`）。首次使用時提供校準向導：

1. 請用戶站在攝影機前，記錄此時的 `normalizedY` 作為基準
2. 請用戶做一次深蹲，記錄最低點的 `normalizedY`
3. `StandUpThreshold = 站立值 + (蹲下值 - 站立值) * 0.3`
4. `SquatThreshold = 站立值 + (蹲下值 - 站立值) * 0.7`

---

## 7. 模組介面定義

### 7.1 ITimerService

```csharp
public interface ITimerService
{
    TimerState State { get; }
    TimeSpan Remaining { get; }
    event EventHandler TimerElapsed;
    event EventHandler<TimeSpan> Tick;

    void Start();
    void Pause();
    void Resume();
    void Reset();
    void SetDuration(TimeSpan duration);
}

public enum TimerState { Idle, Running, Paused, Locked }
```

### 7.2 ILockService

```csharp
public interface ILockService
{
    bool IsLocked { get; }
    event EventHandler Locked;
    event EventHandler Unlocked;

    void Lock();
    void Unlock();
}
```

### 7.3 ISquatDetector

```csharp
public interface ISquatDetector
{
    int RequiredCount { get; set; }
    int CompletedCount { get; }
    bool IsDetecting { get; }

    event EventHandler<int> SquatCompleted;   // 每完成一次
    event EventHandler AllSquatsCompleted;    // 完成所有次數

    void StartDetection();
    void StopDetection();
    void Reset();
    SquatDetectionResult ProcessFrame(Mat frame);
}
```

---

## 8. 錯誤處理策略

| 錯誤情境 | 處理策略 |
|----------|----------|
| 攝影機無法開啟 | 降級至 PIN 確認模式，記錄 `Note = "CameraUnavailable"` |
| EF Core 資料庫初始化失敗 | 使用預設設定繼續運行，不持久化紀錄，顯示托盤警告 |
| Hook 安裝失敗（無管理員權限） | 部分功能降級（無法攔截 Win 鍵），顯示功能受限提示 |
| OpenCV 處理例外 | catch `CvException`，停止當前幀處理，下一幀繼續 |
| 多螢幕視窗建立失敗 | 記錄日誌，僅在主螢幕顯示鎖定視窗 |

---

## 9. 部署與安裝需求

### 9.1 系統需求

| 項目 | 最低需求 |
|------|----------|
| 作業系統 | Windows 10 1903+ / Windows 11 |
| .NET Runtime | .NET 8 Desktop Runtime |
| 記憶體 | 4 GB RAM |
| 磁碟空間 | 200 MB（含 Emgu CV 原生函式庫） |
| 攝影機 | 任何 UVC 相容的 Webcam（建議 720p） |

### 9.2 安裝套件內容

- 主程式（WPF 自含式發布 `win-x64`）
- Emgu CV 原生 DLL（`opencv_world4xx.dll`）
- SQLite 資料庫（首次啟動自動建立於 `%LocalAppData%\StandUp\`）
- 安裝程式：建議使用 **MSIX** 或 **Inno Setup**

### 9.3 開機自動啟動

```csharp
// 寫入 Registry
var key = Registry.CurrentUser.OpenSubKey(
    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
key?.SetValue("StandUp", Application.ExecutablePath);
```

---

*文件版本：1.0.0 | 最後更新：2026-04-26*
