# Pixel Boss — Dark Fantasy 2D Action Boss-Fight (Unity 6)

Trò chơi hành động đối kháng 2D phong cách **Dark Fantasy Pixel Art** xây dựng trên **Unity 6 (6000.6.8f1 / URP 2D)**, nổi bật với hệ thống **Boss AI tự học theo thời gian thực** thích nghi với lối đánh của người chơi qua từng màn.

---

## Tính năng nổi bật

### 1. Boss AI tự học thời gian thực (`BossController.cs`)
Boss không dùng hành vi kịch bản cố định mà kết hợp **4 cơ chế học hành vi nhẹ, chạy trực tiếp trong trận**:
- **Contextual Multi-Armed Bandit + UCB + EMA:**
  - Phân tích **72 tình huống** (`6 hành động người chơi` × `3 cự ly` × `có/không mũi tên bay tới` × `trạng thái nổi giận < 50% HP`).
  - Tự chấm điểm thưởng/phạt sau mỗi chiêu (`Attack`, `Dodge`, `Counter`, `Approach`, `Charge`, `Wave`) và cập nhật theo trung bình trượt **EMA**, giúp Boss nhớ kinh nghiệm mới và quên dần cách cũ khi người chơi đổi chiến thuật.
  - Dùng **UCB** để ưu tiên thử nghiệm chiêu ít dùng và áp dụng phạt lặp lại (`repeatPenalty`) tránh spam một đòn.
- **Đánh giá theo phản ứng người chơi (`ExpectedEval`):** Ghi lại phản ứng mạnh nhất của người chơi trước mỗi đòn đánh (`đứng yên`, `lùi xa`, `nhảy`, `bắn cung`, `dash`, `counter`) để tính giá trị kỳ vọng của từng chiêu.
- **Dự đoán hành động kế tiếp bằng chuỗi Markov (`trans[6, 6]`):** Theo dõi thói quen chuyển trạng thái của người chơi để đón đầu (ví dụ: đoán sắp `Counter` sẽ hạn chế chém bừa; đoán sắp `Shoot` sẽ ưu tiên `Dodge`/`Counter`).
- **Thích nghi trực tiếp vào chiêu thức:**
  - Người chơi hay **Counter** → Boss tự **giả vờ khựng đòn (feint)** ngẫu nhiên để phá nhịp phản đòn.
  - Người chơi hay **Dash / Nhảy né** → Boss mở rộng tầm chém (`hitRadius`).
  - Lưu toàn bộ trí nhớ AI qua `PlayerPrefs` giữa các màn chơi; từ màn 2 mở khóa thêm kỹ năng **Sóng kiếm (`BossWave`)**.

### 2. Nhân vật Cung thủ Dark Fantasy hoàn chỉnh (`control.cs`)
- Tạo hình **Dark Fantasy Ranger** (64×64 pixel art, viền sắc nét) với **8 bộ hoạt ảnh đầy đủ** (`_Right` & `_Left`):
  - `Idle` (6 frame): Đứng thở, áo choàng đung đưa.
  - `Run` (8 frame): Chạy sải bước cầm cung, áo choàng tung bay.
  - `Jump` (6 frame): Nhún đà → Bật lên → Bay lên → Đỉnh nhảy → Rơi → Tiếp đất.
  - `Attack` (10 frame): Rút tên từ ống tên → Nâng cung → Dang tay vươn cung → Kéo dây căng (cánh cung uốn cong) → Giữ nhịp ngắm → **Buông tên** có độ giật → Thu tay.
  - `Dash` (6 frame): Lao nhanh xuyên qua Boss kèm vệt gió và tàn ảnh.
  - `Counter` (8 frame): Dựng khiên đỡ đòn → Lóe sáng parry làm choáng Boss → Bắn phản đòn uy lực.
  - `Hurt` (4 frame) & `Death` (6 frame).

### 3. Hiệu ứng & Môi trường tạo bằng code (Zero-Asset FX)
- **`GameBackground.cs`:** Tự sinh nền trời hoàng hôn, sao nhấp nháy, mặt trăng, núi nhiều lớp parallax, rừng thông, sương mù trôi, tàn lửa bay và vignette. Khi Boss nổi giận (`< 50% HP`), bầu trời chuyển dần sang sắc đỏ.
- **`Fx.cs`:** Hiệu ứng bụi, tia lửa, vòng sóng, dấu cảnh báo `!`, rung camera (`Shake`) và khựng đòn (`HitStop`) an toàn khi đổi/reload scene.
- **`ArenaBounds.cs`:** Tự động tạo 2 bức tường không ma sát cố định ở mép trái và mép phải khung hình (giới hạn theo mặt đất), ngăn người chơi và Boss rơi ra ngoài màn hình.

---

## Phím điều khiển

| Phím | Chức năng |
| --- | --- |
| `A` / `D` hoặc `←` / `→` | Di chuyển trái / phải |
| `Space` | Nhảy |
| `Left Shift` | Dash xuyên qua Boss (có air-dash) |
| `J` | Bắn cung |
| `K` | Phản đòn (Counter / Parry làm choáng Boss) |
| `R` | Chơi lại khi nhân vật chết |
| `Enter` | Sang màn tiếp theo sau khi hạ Boss |
| `F9` (bấm 2 lần) | Xóa sạch dữ liệu AI học được & reset về màn 1 |

> **Mẹo xem AI Boss học:** Chọn GameObject `Boss` trong Unity Inspector và tick vào **`Show Debug`** để hiển thị bảng thống kê lối chơi & quyết định AI trực tiếp trên màn hình.

---

## Cấu trúc dự án

```text
Assets/
├── Scenes/
│   └── SampleScene.unity          # Màn đấu Boss chính (Archer, Boss, Ground, Lighting)
├── Sprites/
│   ├── Archer/                    # 8 bộ sprite Dark Fantasy Archer (Idle, Run, Jump, Dash, Attack, Counter, Hurt, Death)
│   ├── Boss/                      # 6 bộ sprite Boss (Idle, Walk, DodgeDash, ComboAttack, Counter, Hurt)
│   ├── Knight/                    # Bộ sprite Knight dự phòng
│   └── Mage/                      # Bộ sprite Mage dự phòng
└── scripts/
    ├── control.cs                 # Điều khiển nhân vật playercontroller, hoạt ảnh, Dash, Counter, bắn cung
    ├── BossController.cs          # Boss AI tự học (Contextual Bandit + UCB + EMA + Markov) & bộ chiêu thức
    ├── Arrow.cs                   # Mũi tên của người chơi & hàm TryGetThreat cho Boss nhận biết đạn bay tới
    ├── BossWave.cs                # Kỹ năng sóng kiếm của Boss (mở khóa từ màn 2)
    ├── ArenaBounds.cs             # Tường cố định 2 bên khung hình không ma sát
    ├── Fx.cs                      # Hệ thống hiệu ứng hạt, vòng sáng, HitStop, Camera Shake
    └── GameBackground.cs          # Nền hoàng hôn parallax & hiệu ứng môi trường tạo bằng code
```

---

## Yêu cầu & Cách chạy

1. Cài **Unity Hub** và **Unity Editor `6000.6.8f1`** (Unity 6 với URP 2D & Input System).
2. Clone repository này và mở thư mục dự án bằng Unity Hub.
3. Mở scene `Assets/Scenes/SampleScene.unity`.
4. Bấm **Play** (`Ctrl + P`) để trải nghiệm.
