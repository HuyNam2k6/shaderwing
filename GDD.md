# Game Design Document (GDD) — Core Loop & Systems

> **Tên mã dự án (Working Title):** `Shaderwing` *(Tên tạm thời — sẽ đổi sang tên thương mại chính thức sau)*  
> **Phiên bản tài liệu:** 2.1 (Living GDD — Đồng bộ mã nguồn, Khung cân bằng Production & Liên kết Story)  
> **Engine & Công nghệ:** Unity `6000.4.6f1` • URP `17.4.0` • New Input System (`activeInputHandler: 1`) • 100% Procedural Code  
> **Nền tảng mục tiêu:** Mobile (Android / iOS) — hỗ trợ chơi ngang (Landscape) với điều khiển cảm ứng tối ưu  
> **Thể loại:** 3D Procedural Action RPG (Voxel Anime / Fantasy kết hợp Shader phát sáng & VFX tốc độ cao)  
> **Tài liệu Cốt truyện chi tiết:** [STORY.md](./STORY.md)

---

## 1. Tổng Quan, Bối Cảnh & Trụ Cột Thiết Kế (Game Pillars)

Dự án *(Working Title: `Shaderwing`)* là tựa game **Action RPG 3D** phong cách Voxel Anime / Fantasy trên Đảo Bay Anh Đào, nơi người chơi tự do chuyển đổi **3 Hệ chiến đấu**, săn quái và **Đấu Boss Rồng Cổ Đại**, cày **Trang Bị Đỏ chỉ số ngẫu nhiên**, tích lũy **EXP / Linh Lực / Xích Long Pháp Châu** để **Đột Phá Cảnh Giới** từ *Phàm Nhân* lên *Long Thần*.

### Tóm tắt Bối cảnh & Cốt truyện *(Xem chi tiết tại [STORY.md](./STORY.md))*
- **Phong cách:** **Anime / Fantasy** (Shonen Action trên thế giới Đảo Trời *Sky Realms*).
- **Biến cố:** Trong *Đêm Nguyệt Thực*, một vết nứt bóng tối xuất hiện cuối **Đảo Anh Đào (*Sakura Sanctuary*)**, khiến **Hắc Long Cổ Đại** bị ma lực hắc ám tha hóa và quái vật tràn khắp đảo.
- **Nhân vật chính:** Chiến binh trẻ sở hữu **Linh Hồn Cộng Hưởng (*Tri-Soul Resonance*)**, tự do chuyển đổi giữa 3 sức mạnh (*Tu La*, *Kiếm Thánh*, *Long Tộc*), truy tìm mảnh **Thánh Giáp & Cánh Xích Diễm Long** để thanh tẩy Hắc Long và mở ra bầu trời tới các Đảo Trời mới.

### 4 Trụ cột cốt lõi (Design Pillars)
1. **Chiến đấu mãn nhãn, đã tay (High-Impact Action):** Combo đánh thường liền mạch, 4 chiêu thức mỗi hệ (kèm Tuyệt Kỹ Ẩn), trạng thái Biến Thân / Pháp Tướng (*Susanoo*, *Kiếm Vực*, *Long Hồn*), nhảy đạp gió (`AirStep`), hitstop, số sát thương nổi và **Slow-Mo kết liễu độc quyền** khi hạ Boss Rồng.
2. **Cảm giác "Nhảy vọt sức mạnh" rõ rệt (Exponential Power Fantasy):** Tiến trình sức mạnh đa tầng: *Lên Cấp Lv* ➔ *Nâng 4 Chỉ Số Gốc & 4 Chiêu Thức* ➔ *Săn Đồ Đỏ random chỉ số* ➔ *Đột Phá Sao (0–5★)* ➔ *Đột Phá 11 Cảnh Giới*.
3. **Thẩm mỹ Voxel phát sáng 100% Procedural:** Toàn bộ nhân vật, Bộ Giáp Xích Long 3D, Cánh Xích Diễm Long đập bay theo trạng thái đất/không, quái vật, Boss Rồng và bản đồ Đảo Bay đều sinh bằng code C# & Shader, nhẹ dung lượng nhưng sắc nét và hoành tráng.
4. **Tối ưu Mobile-first:** Vật lý Raycast hạn chế tối đa `Rigidbody`/`Collider` thừa, bố cục HUD chuẩn tầm ngón cái, chặn xuyên click UI hoàn toàn.

---

## 2. Sơ Đồ Core Loop Tổng Thể (Game Core Loop)

```mermaid
flowchart TD
    A["1. Khởi đầu / Quảng trường Cây Anh Đào\n(Chọn 1 trong 3 Hệ: Tu La / Kiếm Thánh / Long Tộc)"] --> B["2. Chiến đấu PvE & Săn Boss\n(Farm bãi quái thường / Bấm thẻ Đấu Boss Rồng)"]
    B --> C["3. Nhận Tài Nguyên & Chiến Lợi Phẩm\n(EXP • Linh Lực • Xu Vàng • Xích Long Pháp Châu • Đồ Đỏ Random)"]
    C --> D["4. Quản Lý Túi Đồ 40 Ô & Nâng Cấp\n(Mặc đồ chỉ số cao • Lên Cấp Lv • Nâng Chiêu 1..10)"]
    D --> E["5. Đột Phá & Tiêu Thụ Tài Nguyên\n(Đột Phá Sao 0..5★ • Đột Phá 11 Cảnh Giới\nCường Hóa / Bán Đồ Dư / Cửa Hàng*)"]
    E --> F["6. Hoàn Thành Nhiệm Vụ & Tăng Lực Chiến\n(Nhận thưởng 6 Nhiệm Vụ • Quy đổi Vàng/Kim Cương)"]
    F -->|"Mạnh hơn vượt trội — Chinh phục Boss bậc cao hơn"| B
```

> *Ghi chú: Các mục có dấu `*` là mắt xích cần hoàn thiện ở Ưu tiên số 1 (xem Mục 9) để khép kín hoàn toàn vòng tiêu thụ Vàng và Đồ dư.*

---

## 3. Phân Tích 3 Tầng Vòng Lặp (3-Tier Loop Architecture)

### 3.1. Micro Loop (Vòng lặp từng giây – phút | Trong chiến đấu)
Mục tiêu: Tạo nhịp chiến đấu hưng phấn, không bị đơn điệu kiểu "đứng yên bấm 1 nút".
1. **Tiếp cận & Né tránh:** Di chuyển bằng Joystick 4 hướng, nhảy đạp gió (`AirStep`) vượt địa hình hoặc né chiêu diện rộng của Boss (Cánh Xích Diễm Long tự bung rộng và đập mạnh khi trên không).
2. **Xây nhịp Combo:** Đánh thường combo 3 đòn để tích nhịp chiến đấu và tăng tỉ lệ chí mạng (`ComboCritBonus`), đồng thời hồi Nội năng (`Energy`) theo thời gian.
3. **Bùng nổ Kỹ năng & Ultimate:** Xả bộ 4 chiêu thức theo Hệ khi Nội năng đủ; kích hoạt trạng thái **Pháp Tướng / Kiếm Vực / Long Hồn** để nhận buff chí mạng (Susanoo đạt 100% chí mạng; Kiếm Vực / Long Hồn +15% chí mạng) và tầm đánh khổng lồ.
4. **Khoảnh khắc cao trào (Payoff):** Hạ gục **Boss Rồng Cổ Đại** ➔ kích hoạt **Slow-Mo kết liễu điện ảnh** ➔ mưa chiến lợi phẩm (Xu Vàng nằm phẳng trên mặt đất, Xích Long Pháp Châu, Đồ Đỏ phát sáng) bung ra quanh bãi chiến trường.

### 3.2. Core / Session Loop (Vòng lặp theo phiên chơi | 10 – 30 phút)
Mục tiêu: Mỗi phiên chơi 15 phút đều có ít nhất 2–3 cột mốc tiến bộ rõ ràng.
1. **Farm bãi quái thường:** Kiếm nhanh `+120 EXP` mỗi quái, tích Linh Lực, Xu Vàng và tiến độ Nhiệm Vụ.
2. **Săn Boss thường & Đấu Boss Rồng:** Dùng thẻ **Đấu Boss** trên HUD để dịch chuyển nhanh tới Đấu trường Boss Rồng (`+800 EXP` Boss thường / `+3,500 EXP` Boss Rồng), săn **Trang Bị Đỏ** và **Xích Long Pháp Châu**.
3. **Kiểm tra Túi Đồ 40 ô:** Lọc theo 6 tab (*Tất Cả | Áo | Quần | Giày | Vũ Khí | Khác*), so sánh chỉ số ngẫu nhiên (random roll) để thay món mạnh hơn, xoay 360° / zoom ngắm ngoại hình 3D.
4. **Nhận thưởng Nhiệm Vụ & Lên Cấp:** Mở popup **Nhiệm Vụ** khi thấy chấm đỏ thông báo, nhận thưởng EXP / Vàng / Kim Cương; tận hưởng banner **LÊN CẤP `Lv.X`** (+150 Công, +1,200 HP, +45 Giáp, +200 Nội Năng vĩnh viễn + hồi đầy máu/nội năng).

### 3.3. Meta / Long-Term Loop (Vòng lặp dài hạn | Nhiều ngày – Nhiều tuần)
Mục tiêu: Giữ động lực quay lại mỗi ngày và tạo mục tiêu tối thượng (End-game).
1. **Đột Phá 11 Cảnh Giới Tu Luyện (`BreakthroughRealm` 0 ➔ 10):**
   - Lộ trình: *Phàm Nhân ➔ Luyện Khí ➔ Trúc Cơ ➔ Kim Đan ➔ Nguyên Anh ➔ Hóa Thần ➔ Luyện Hư ➔ Hợp Thể ➔ Đại Thừa ➔ Võ Thánh ➔ Long Thần*.
   - Mỗi bậc nhân hệ số tổng sức mạnh cực lớn (`+48%` Công tổng, `+35%` HP & Giáp tổng mỗi cảnh giới) — chìa khóa để vượt qua các mốc Boss hàng triệu HP.
2. **Tối ưu Bộ Trang Bị Xích Long 5★ (Min-Maxing):**
   - Săn nhiều bản sao Đồ Đỏ để tìm món có **chỉ số ngẫu nhiên (roll) chạm trần** cho đủ 5 ô trang bị (*Vũ Khí theo Hệ, Áo Giáp, Quần, Giày, Cánh*).
   - Dùng **Xích Long Pháp Châu** đột phá từ `0★` lên `5★`.
3. **Luyện 4 Chiêu Thức lên Cấp 10 MAX & Đẩy Chỉ Số Gốc:**
   - Nâng 4 kỹ năng từ Cấp 1 (`+0%`) lên Cấp 10 MAX (`+500%` sát thương), kết hợp bộ đếm thời gian thực theo **UTC Ticks** (tắt game mở lại vẫn tiếp tục đếm ngược — tạo lý do quay lại game sau 15 phút / 1 giờ / 3 giờ / 24 giờ).
4. **Chinh phục Thang Boss Leo Thang *(Mục tiêu mở rộng ưu tiên)*:** Vượt Boss Rồng theo từng Bậc khó (`Tier 1 ➔ Tier N`) để mở khóa mốc lực chiến mới.

---

## 4. Hệ Thống Nhân Vật (3 Hệ) & Công Thức Sức Mạnh

### 4.1. Ba Hệ Chiến Đấu (Chuyển đổi linh hoạt)
| Hệ Nhân Vật | Vai Trò & Phong Cách | Vũ Khí Đỏ Chuyên Biệt | Trạng Thái Đỉnh Cao (Ultimate Buff) |
| :--- | :--- | :--- | :--- |
| **Tu La (Asura)** | Cận chiến bạo kích, đấm combo cận thân + Thiên Thạch nổ diện rộng | **Huyết Long Quyền Giáp** (Đầu rồng cẳng tay + 5 móng vuốt lửa) | **Susanoo (Quỷ Thức Tỉnh):** Triệu hồi Pháp Tướng song kiếm, **100% Chí Mạng** |
| **Kiếm Thánh (Blade Master)** | Tốc độ cao, vệt chém sắc lẹm, phạm vi trung – rộng | **Xích Long Thần Kiếm** (`CrimsonDragonBlade`) | **Kiếm Vực (Blade Domain):** Trận kiếm bao phủ, **+15% Chí Mạng** & cường hóa sát thương |
| **Long Tộc (Dragonkin)** | Pháp sư chiến đấu tầm trung – xa, hiệu ứng rồng áp đảo | **Xích Long Châu** (`CrimsonDragonOrb`) | **Long Hồn (Dragon Spirit):** Rồng hộ vệ & Long Thần Xung Kích, **+15% Chí Mạng** |

### 4.2. Cấu Trúc Chỉ Số (Stats Architecture)
- **4 Chỉ số gốc:** `Sức Đánh Gốc`, `HP Gốc`, `Giáp Gốc`, `Nội Năng Gốc`.
- **Chỉ số từ Trang Bị:** Cộng thẳng `rolledAtk`, `rolledArmor`, `rolledHp`, `rolledEnergy`, `rolledCritChancePct`, `rolledCritDamagePct` (nhân thêm theo số Sao `0..5★`).
- **Hệ số Cảnh Giới:** Nhân tổng Công và tổng HP/Giáp theo 11 bậc Cảnh Giới (*Phàm Nhân* ➔ *Long Thần*).
- **Chí Mạng:** Gốc `20%` tỉ lệ chí mạng, `175%` sát thương chí mạng (cộng dồn từ Trang Bị, Combo và Ultimate Buff).

### 4.3. Khung Cân Bằng Chỉ Số Chuẩn (Production Balance vs. Dev Drop-Test Build)

> **Lưu ý quan trọng về bản hiện tại (Dev / Drop-Test Build):**  
> Nhân vật trong code hiện tại đang cố tình đặt chỉ số rất cao (ví dụ `HP ~2.1M`, `Nội năng ~929k`, `Kim Cương ~99.9M`, cộng `+150 Công / +1,200 HP` mỗi cấp, Cảnh Giới `+48%`/bậc, Chiêu thức `+500%`) **chỉ để phục vụ việc test nhanh cơ chế rơi đồ (drop-loot)**. Khi chuyển sang bản chơi chính thức (**Production**), toàn bộ hệ thống sẽ được hạ đồng bộ về thang số gọn dưới đây để tránh lạm phát số học và giữ giá trị từng lần nâng cấp.

#### A. Chuẩn Nhịp Chiến Đấu (TTK — Time To Kill)
Mọi con số HP / ATK phải bám theo nhịp trận đấu mục tiêu:
- **Quái thường cùng giai đoạn:** Hạ gục sau **3–4 đòn đánh thường** hoặc **1 chiêu thức**.
- **Boss thường cùng giai đoạn:** Đánh trong **15–25 giây** (2–3 lượt xả combo + kỹ năng).
- **Boss Rồng cùng bậc:** Đánh trong **45–90 giây** (đủ căng thẳng để né chiêu, bật Ultimate và tận hưởng Slow-Mo kết liễu).

#### B. Thang Chỉ Số Gọn (Production Clean Scale)
| Giai đoạn | Công (`ATK`) | Máu (`HP`) | Giáp (`Armor`) | Nội Năng (`Energy`) | Máu Quái / Boss tương ứng |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Đầu game** (`Lv.1 – 20`, Phàm Nhân – Trúc Cơ) | `25 ➔ 250` | `200 ➔ 2,500` | `10 ➔ 150` | **`100 ➔ 200`** | Quái: `120 – 1,200`<br>Boss thường: `1,000 – 8,000` |
| **Giữa game** (`Lv.21 – 60`, Kim Đan – Hóa Thần) | `300 ➔ 2,000` | `3,000 ➔ 20,000` | `180 ➔ 1,000` | **`200 ➔ 350`** | Quái: `2,000 – 12,000`<br>Boss Rồng Tier 1: `40,000 – 120,000` |
| **Cuối game** (`Lv.61 – 100`, Long Thần + Đồ Đỏ 5★) | `2,500 ➔ 12,000` | `25,000 ➔ 100,000` | `1,200 ➔ 4,500` | **`350 ➔ 500`** | Boss Rồng Tier cuối: `400,000 – 1,200,000` |

> **Quy tắc Nội Năng:** Không để Nội Năng tăng lên hàng trăm nghìn; giữ cố định gọn trong khoảng **`100 – 500`** (mỗi chiêu tốn `20 – 80` điểm) để người chơi liếc mắt là biết ngay mình tung được mấy chiêu.

#### C. Kiểm Soát Hệ Số Nhân & Thang Tiền Tệ (Production Targets)
- **Lên cấp `Lv`:** Cộng đều **`+10 Công / +80 HP / +4 Giáp / +4 Nội Năng`** mỗi cấp (thay vì `+150 Công / +1,200 HP`).
- **Đột Phá 11 Cảnh Giới:** **`+15% Công` & `+12% HP/Giáp`** mỗi bậc (tối đa `2.5x` ở *Long Thần*, thay vì `5.8x`).
- **4 Chiêu Thức (Cấp 1 ➔ 10):** **`+0% ➔ +150%`** sát thương (gấp `2.5x`, thay vì `+500%`), kèm giảm hồi chiêu nhẹ tại mốc Cấp 5 và Cấp 10.
- **Xu Vàng & Kim Cương:** Quái rơi `15 – 80 Vàng`, Boss rơi `300 – 2,000 Vàng`; giá Cường hóa/Shop nằm trong khoảng `500 – 50,000 Vàng`. Kim Cương Xanh khởi đầu sạch (`0` hoặc `100`), thưởng Nhiệm Vụ `20 – 150 KC`; tách công cụ bơm chỉ số/tiền tệ vào **nút Dev/Debug riêng** khi cần test.

---

## 5. Hệ Thống Trang Bị, Phẩm Chất & Túi Đồ 40 Ô

### 5.1. Thang Phẩm Chất Trang Bị (4 Bậc Gọn — Rarity Tiers)
Để người chơi có cảm giác leo bậc rõ rệt mà không bị loãng vật phẩm, trang bị được chia làm **4 bậc màu**:

| Bậc | Màu sắc | Tên Phẩm Chất | Nguồn Rơi & Vai Trò | Trạng Thái Code |
| :---: | :--- | :--- | :--- | :--- |
| **1** | **Xanh Lá** | Khá (*Uncommon*) | Trang bị khởi đầu / rơi từ bãi quái thường đầu game (chủ yếu dùng sớm hoặc bán lấy Vàng) | Đã có Đồ Thường cơ bản |
| **2** | **Xanh Dương** | Hiếm (*Rare*) | Rơi từ quái tinh anh & Boss nhỏ — bước đệm chỉ số trước khi săn Boss Rồng | Dự kiến bổ sung Production |
| **3** | **Tím / Vàng** | Sử Thi – Huyền Thoại (*Epic / Legendary*) | Rơi từ Boss thường & Boss Rồng Tier thấp — chỉ số random cao, phát sáng mạnh | Dự kiến bổ sung Production |
| **4** | **Đỏ** | Thần Thoại (*Mythic*) | **Đỉnh cao nhất — Bộ Xích Long 3D** rơi từ Boss Rồng, có hiệu ứng lửa, random chỉ số trần cao & Đột Phá `0..5★` | **Đã hoàn thiện 100%** |

### 5.2. Danh mục Trang Bị Đỏ (`RedItemKind`) & 5 Ô Trang Bị
- **3 Vũ Khí theo Hệ:** `CrimsonDragonGauntlets` (Tu La), `CrimsonDragonBlade` (Kiếm Thánh), `CrimsonDragonOrb` (Long Tộc).
- **4 Trang Bị chung 3 Hệ:** `CrimsonDragonArmor` (Áo Giáp Đầu Rồng), `CrimsonDragonPants` (Quần Vảy Rồng), `CrimsonDragonBoots` (Ủng Móng Vuốt), `CrimsonDragonWings` (Cánh Xích Diễm Long).
- **Vật phẩm Đột Phá:** `CrimsonDragonOrb` (Xích Long Pháp Châu — xếp chồng số lượng).

### 5.3. Cơ chế Túi Đồ & Trưng Bày
- **Sức chứa:** Lưới **40 ô (`5 × 8`)** cuộn mượt, hỗ trợ 6 tab lọc (*Tất Cả, Áo, Quần, Giày, Vũ Khí, Khác*), nút **Sắp Xếp** và **Xóa**.
- **Hiển thị 3D trực tiếp:** Mặc bất kỳ món nào sẽ thay đổi ngay mesh 3D trên nhân vật; hỗ trợ xoay 360°, phóng to/thu nhỏ (`Zoom`) và xem bảng `Chỉ Số Nhân Vật`.
- **Thời Trang tách biệt (`CharacterWardrobe`):** 6 mục ngoại hình độc lập (*Mũ, Băng Đô, Mặt, Áo Choàng/Cánh, Màu Đồ, Màu Tóc*).
- **Lưu trữ bền vững:** Tự động lưu JSON qua `PlayerPrefs` (`Shaderwing_RedLootInv_v1`), giữ nguyên danh sách đồ, chỉ số roll, số sao, cảnh giới và ô đang mặc.

---

## 6. Hệ Thống Kinh Tế (Economy — Sources & Sinks)

Đây là phần **quan trọng nhất** để đảm bảo game không bị lạm phát tài nguyên hoặc mất động lực cày:

| Tài Nguyên | Nguồn Vào (Sources — Đã có) | Nguồn Tiêu Thụ (Sinks — Hiện tại) | Điểm Gãy & Giải Pháp Khép Kín (Cần bổ sung) |
| :--- | :--- | :--- | :--- |
| **EXP** | Quái thường (`+120`), Boss thường (`+800`), Boss Rồng (`+3,500`), Thưởng Nhiệm Vụ | Tự động tiêu thụ khi **Lên Cấp `Lv`** | Đã khép kín tốt. Cần thêm hiển thị **Lực Chiến (CP)** nhảy số khi lên cấp. |
| **Linh Lực (`skillPoints`)** | Đánh quái, hạ Boss | Nâng cấp 4 Chỉ số gốc & 4 Chiêu thức (Cấp 1 ➔ 10, tốn tới `5,000,000` ở bậc cuối) | Đã khép kín tốt, đường cong lũy tiến rõ rệt. |
| **Xích Long Pháp Châu (`CrimsonDragonOrb`)** | Rơi từ Boss, Thưởng Nhiệm Vụ | **Đột Phá Sao Trang Bị (`0..5★`)** & **Đột Phá Cảnh Giới (`0..10`)** | Đã có đầu ra cực mạnh; nên cho phép đổi/mua giới hạn ở Cửa Hàng hoặc Sự Kiện. |
| **Xu Vàng (`Gold`)** | Rơi từ Quái/Boss (đồng xu 3D nằm đất), Nhiệm Vụ, **Quy đổi từ Kim Cương Xanh** (`100 KC ➔ 50k`, `500 KC ➔ 300k`, `1k KC ➔ 700k`, `5k KC ➔ 4M`) | **CHƯA CÓ NƠI TIÊU CHÍNH** *(Điểm gãy lớn nhất)* | **Cần bổ sung ngay:** Dùng Xu Vàng để **Cường Hóa Trang Bị (`+1..+15`)**, mua **Bình Máu / Buff / Đá Cường Hóa** trong Cửa Hàng, và tẩy lại chỉ số (Reroll). |
| **Kim Cương Xanh (`BlueDiamond`)** | Popup **Nạp Kim Cương** (4 gói nạp), Thưởng Nhiệm Vụ / Sự Kiện | Quy đổi sang Xu Vàng | **Cần bổ sung:** Rút ngắn thời gian chờ nâng chiêu (`UTC Ticks`), mua Rương Đồ Đỏ / Gói Đặc Quyền VIP trong Cửa Hàng. |
| **Đồ Đỏ Dư (40 ô Túi)** | Rơi từ Boss & Quái mạnh | Chỉ có nút **Xóa** *(Lãng phí cảm giác loot)* | **Cần bổ sung ngay:** Nút **Bán / Phân Giải** lấy Xu Vàng + Mảnh Xích Long Pháp Châu / Đá Cường Hóa. |

---

## 7. Bản Đồ, Hệ Thống 3 NPC Thế Giới & Quái Vật / Boss

- **Bản đồ Đảo Bay Voxel (`ProceduralSkyIslandMap`):**
  - **Quảng trường Trung tâm (Safe Zone):** Cây Anh Đào khổng lồ phát sáng, đèn lồng, lối mòn, cầu gỗ qua sông suối và thác nước đổ xuống tầng mây.
  - **Hệ thống 3 NPC Chuyên Trách (Bắt buộc đến tận nơi tương tác — bỏ nâng cấp từ xa):**
    1. **Dưới gốc Cây Anh Đào (Quảng trường Trung tâm) — NPC Thương Nhân Anh Đào:** Chuyên **Mua & Bán vật phẩm** (bán nhanh trang bị dư trong Túi Đồ 40 ô lấy Xu Vàng; mua Bình Hồi Máu, Xích Long Pháp Châu, Rương Đồ Đỏ bằng Xu Vàng / Kim Cương).
    2. **Trong Hang Núi Tuyết (phía Bắc – Tây Bắc) — NPC Sư Phụ Kỹ Năng:** Chuyên **Nâng cấp 4 Chiêu thức, Chỉ số gốc & Đột Phá 11 Cảnh Giới**.
    3. **Trong Hang Đá Lửa (phía Đông Nam) — NPC Thợ Rèn Long Hỏa:** Chuyên **Chế tạo (Rèn) Trang bị mới** + **Nâng cấp / Đột phá Sao Trang bị** (kèm lò rèn & đe phát sáng 3D).
  - **Các bãi quái ngoại vi (`EnemyCampSpawner`):** Phân bổ quái thường và Boss thường để farm EXP / Xu Vàng / Linh Lực.
  - **Đấu trường Boss Rồng:** Khu vực chuyên biệt cho **Boss Rồng Cổ Đại (`AncientDragonBoss`)**, có nút **Tham Gia »** trên thẻ `Đấu Boss` dịch chuyển thẳng tới nơi.
  - **Môi trường động:** Hỗ trợ chuyển đổi bầu trời ngày/đêm (`Trời (T)`).

---

## 8. Giao Diện Mobile (HUD) & Trải Nghiệm Người Dùng (UI/UX)

- **Góc trên trái:** Avatar tròn viền vàng + huy hiệu `Lv.X`, tên nhân vật, 3 thanh chỉ số (`HP` đỏ, `Nội năng` xanh, `EXP` vàng-tím); 2 nút tròn xếp dọc bên dưới (**Túi Đồ**, **Kỹ Năng**).
- **Góc trên phải:** 3 thẻ tiền tệ tự co giãn theo độ rộng số (**Xu Vàng** ➔ mở Quy Đổi Vàng, **Kim Cương Xanh** ➔ mở Nạp Kim Cương, **Xích Long Pháp Châu**) + nút **Cài Đặt (`⚙`)**; bên dưới là 4 nút tròn (**Sự Kiện**, **Nhiệm Vụ** có chấm đỏ, **Cửa Hàng**, **Đặc Quyền**) và thẻ **Đấu Boss** (kèm 2 nút mini *Đổi Hệ* & *Trời*).
- **Góc dưới trái:** Joystick 360° có 4 mũi tên hướng; khi mở Túi Đồ chuyển thành 3 nút *Xoay 360°*, *Zoom*, *Thời Trang*.
- **Góc dưới phải:** Cụm nút Đánh thường, Nhảy và các nút Kỹ năng theo Hệ.
- **Quy chuẩn tương tác:** Chặn click xuyên UI (`IsPointOverAnyHudButton` + `IsPointOverTopHud`), tự khóa di chuyển/tấn công khi mở bất kỳ Popup/Bảng nào.

---

## 9. Lộ Trình Phát Triển Thực Chiến (Prioritized Roadmap)

Để tránh dàn trải phạm vi (Scope Creep), lộ trình được chia chặt theo thứ tự ưu tiên từ cốt lõi đến mở rộng:

### Giai đoạn A — Đã hoàn thành (Baseline hiện tại)
- [x] Bản đồ Đảo Bay Voxel + Chu kỳ bầu trời + Vật lý Raycast.
- [x] 3 Hệ nhân vật + Combo + 4 Chiêu thức + Ultimate Buff + VFX + Cánh Xích Diễm Long 3D.
- [x] Quái thường, Boss thường, Boss Rồng Cổ Đại + Slow-Mo kết liễu Boss Rồng.
- [x] Bộ Đồ Đỏ 3D đầy đủ + 10 Icon RPG trong suốt + Loot 3D ngoài bản đồ + Túi Đồ 40 ô + Save JSON Kho Đồ.
- [x] Hệ thống EXP/Lên Cấp, Linh Lực, Nâng cấp Chỉ số/Chiêu thức (UTC Ticks), Đột Phá Sao & 11 Cảnh Giới.
- [x] HUD Mobile hoàn chỉnh + Popup Nạp Kim Cương + Popup Quy Đổi Vàng + 6 Nhiệm Vụ chuyên sâu.

### Giai đoạn B — Ưu tiên số 1: Khép kín Core Loop (Làm ngay tiếp theo)
- [ ] **Bán / Phân giải Đồ Đỏ dư** trong Túi Đồ 40 ô lấy Xu Vàng / Nguyên liệu (thay cho chỉ có nút Xóa).
- [ ] **Hệ thống Cường Hóa Trang Bị (`+1` ➔ `+15`)** tiêu thụ Xu Vàng (tạo đầu ra thực sự cho Vàng & tính năng Đổi Vàng).
- [ ] **Thang Boss Rồng Leo Thang (`Tier 1 ➔ Tier N`):** Tăng dần máu, sát thương và trần chỉ số đồ rơi để tạo mục tiêu sau khi hạ Boss lần đầu.
- [ ] **Đồng bộ hạ số sang Production Balance (3 điểm cùng lúc):** Hạ đồng bộ chỉ số & công thức tăng cấp (`PlayerStats.cs` / `RedLootInventory.cs`), HP/sát thương Quái & Boss (`ProceduralEnemy.cs`), và bảng giá/thưởng Xu Vàng – Kim Cương (tách chế độ bơm số test vào nút Dev/Debug riêng) sau khi xong giai đoạn test drop.
- [ ] **Full Save System:** Lưu đồng bộ 100% chỉ số gốc, cấp độ, tiền tệ, cường hóa, trang bị và nhiệm vụ.

### Giai đoạn C — Ưu tiên số 2: Xóa "nút chết" & Tăng giữ chân (Retention)
- [ ] **Cửa Hàng (Shop):** Mua Bình Máu, Đá Cường Hóa, Rương Đồ Đỏ bằng Vàng / Kim Cương.
- [ ] **Sự Kiện (Events) & Đặc Quyền (VIP/Perks):** Điểm danh, quà mốc Lên Cấp / mốc Hạ Boss.
- [ ] **Chỉ số Lực Chiến (Combat Power)** nhảy số nổi bật khi mạnh lên + **Quest Tracker** nhỏ gọn dẫn dắt 2 phút đầu.
- [ ] **Vòng lặp Sinh tồn:** Nút dùng Bình Máu khi đánh Boss + xử lý Hồi sinh tại Quảng trường Cây Anh Đào khi hết HP.

### Giai đoạn D — Phase Mở Rộng (Chỉ làm sau khi Giai đoạn B & C đã thật sự cuốn)
- [ ] **Chợ / Giao dịch P2P (`TradeOfferData`):** Đã chuẩn bị sẵn cấu trúc dữ liệu trong `RedLootInventory.cs`.
- [ ] **Multiplayer Online (Fish-Networking) & PvP Arena:** Đồng bộ di chuyển, kỹ năng, VFX, máu cho nhiều người chơi.
- [ ] **Tối ưu hiệu năng & Build APK thực tế:** Kiểm tra FPS, nhiệt máy và kích thước nút bấm trên điện thoại Android thật.

---

## 10. Quy Chuẩn Kỹ Thuật (Technical Guardrails)

- **Input:** Chỉ dùng `UnityEngine.InputSystem` (`Keyboard.current`, `Mouse.current`, `Touchscreen.current`), tuyệt đối không dùng `UnityEngine.Input` cũ.
- **Vật lý & Hiệu năng Mobile:** Ưu tiên **Raycast** cho di chuyển/va chạm; không gắn `MeshCollider` lên lá cây, hoa cỏ, dây rủ, mây, nước trang trí; đảm bảo địa hình, thân cây và công trình cứng có collider đầy đủ.
- **An toàn Editor:** Mọi object sinh trong `[ExecuteAlways]` gắn `HideFlags.DontSave` và bảo vệ `UnityEditor.Selection` trước khi `DestroyImmediate`.
- **Kiểm soát chất lượng:** Mọi thay đổi C# bắt buộc vượt qua biên dịch Roslyn (`Assembly-CSharp.dll`) với **0 lỗi, 0 cảnh báo** trước khi bàn giao.

---

## 11. Kiến Trúc Đa Bản Đồ (Multi-Scene Portal Progression)

Để đảm bảo nhịp độ tiến triển RPG rõ ràng và giữ RAM/FPS tối ưu trên Mobile, thế giới game được chia thành **nhiều Scene bản đồ riêng biệt** kết nối qua **Cổng Dịch Chuyển (Dimensional Portal)**:

| Bản đồ / Scene | Vai trò | Quái & Rơi Xu Vàng | Trạng thái |
| :--- | :--- | :--- | :--- |
| **Map 1 — Đảo Anh Đào (Hub & Tân Thủ)** | Thành chính đặt **3 NPC trung tâm** (Thương Nhân, Sư Phụ Võ Đạo, Thợ Rèn) + **7 bãi farm quái yếu** phân bổ 4 hướng + 3 Boss khu vực + World Boss Hắc Long Ban Đêm. | **100% quái thường rơi Xu Vàng 3D** (`2–4` xu/con) ra mặt đất; Boss khu vực rơi `8` xu lớn; đặt sẵn **Cổng Portal Map 2** tại lối đi Đông Bắc. | Đã triển khai |
| **Map 2 — Vùng Đất Trung Cấp (Scene mới)** | Bản đồ chiến đấu cấp trung (Hẻm Núi Dung Nham / Đỉnh Băng Giá), quái khỏe hơn, thưởng Vàng & Pháp Châu cao hơn, Boss mới. | Quái trung cấp + Boss Map 2 + Portal quay về Map 1 & sang Map 3. | Kế hoạch tiếp theo |
| **Map 3 — Vực Thẳm / Thánh Điện Endgame** | Khu vực Endgame cho nhân vật đã đột phá Cảnh Giới cao & mặc bộ Đồ Đỏ nâng sao. | Quái tinh anh + Raid/World Boss Endgame. | Kế hoạch mở rộng |
