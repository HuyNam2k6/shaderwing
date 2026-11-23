# Game Design Document (GDD) — Project `shaderwing`

## 1. Tổng quan (Overview)
- **Nền tảng:** Mobile (Android / iOS) — Unity 3D (URP `17.4.0`, New Input System).
- **Phong cách đồ họa:** 100% Procedural Code (Voxel / Blocky kiểu Minecraft + Shader/VFX phát sáng + Procedural Animation).
- **Thể loại:** Action RPG / Arena Multiplayer (hỗ trợ tối đa ~100 người chơi qua Fish-Networking).

---

## 2. Vòng lặp gameplay cốt lõi (Core Loop)
1. **Vào trận:** Người chơi spawn vào bản đồ Voxel.
2. **Di chuyển & Chiến đấu:** Dùng Joystick ảo di chuyển, bấm nút chém (combo + vệt chém VFX), dùng kỹ năng, né/lướt, nhảy.
3. **Tích nộ / Chakra:** Đánh quái, đánh Boss Rồng hoặc PvP để tích thanh năng lượng.
4. **Bật Susanoo (Ultimate):** Khi đầy thanh nộ, triệu hồi Quỷ 2 sừng mặt đỏ cầm 2 kiếm sau lưng (tăng sát thương, tầm đánh rộng, giáp trâu).
5. **Thưởng, Bán đồ & Giao dịch (Economy & Trading):**
   - Săn Boss Rồng / PvP rơi ra **Kiếm hiếm, Nguyên liệu, Skin/Màu Susanoo, Vàng**.
   - **Phẩm chất vũ khí (Viền phát sáng trên thanh kiếm):**
     - **Xanh lá (Uncommon):** Viền phát sáng xanh lá nhẹ.
     - **Vàng (Rare):** Viền phát sáng vàng rực.
     - **Cam đỏ (Epic):** Viền phát sáng cam đỏ rực lửa.
     - **Tím rực (Mythic/Legendary):** Viền phát sáng tím rực rỡ + hiệu ứng hạt năng lượng.
   - **Bán đồ (Shop/NPC):** Bán trang bị dư lấy Vàng để nâng cấp chỉ số hoặc mua vật phẩm.
   - **Giao dịch (Player-to-Player Trade):** Người chơi có thể mở bảng Trade trực tiếp với nhau để trao đổi kiếm, nguyên liệu hoặc Vàng.

---

## 3. Hệ thống Nhân vật (3 Hệ) & Giao diện Mobile (HUD)
- **Góc trên trái:** Thanh **HP (Máu)** và **Nội năng (Chakra)** (dùng chung cho cả Skill thường lẫn Ultimate, tự hồi theo thời gian).
- **Góc trên phải:** **Vàng (Gold Coins)**, **Kim Cương (Diamonds)** và nút **Sự kiện (Events)**.
- **Góc dưới trái:** **Joystick tròn 360°** mượt mà để di chuyển.
- **Góc dưới phải:** Nút **Đấm/Chém** chính ở tầm ngón cái; nút **Nhảy** đặt phía sau/trên nút Đấm để nhường chỗ rộng rãi bên trong cho các nút **Skill** & **Ultimate**. Vuốt vùng trống bên phải để xoay camera.
- **3 Hệ nhân vật riêng biệt:**
  1. **Hệ Tu La (Asura — Đánh tay):**
     - **Đánh thường:** Đấm combo 3 đòn liên tiếp.
     - **Skill — Thiên Thạch Giáng Thế (Meteor Drop):** Nhảy vọt lên trời, mây tách ra, triệu hồi **thiên thạch khổng lồ** rơi xuống nổ tung gây sát thương cực lớn.
     - **Ultimate — Quỷ Thức Tỉnh (Susanoo):** Triệu hồi Quỷ 2 sừng mặt đỏ cầm 2 kiếm sau lưng trong 15s; mỗi cú đấm của bạn sẽ điều khiển Quỷ vung song kiếm khổng lồ chém theo nhịp.
  2. **Hệ Kiếm Thánh (Blade Master — Cầm Kiếm):**
     - **Đánh thường:** Chém combo 3 nhát kèm **VFX vệt chém** (màu theo phẩm chất viền kiếm: Xanh lá / Vàng / Cam đỏ / Tím rực).
     - *(Skill nâng cao Phase 2: Thập Tự Trảm, Ảnh Phân Thân Trảm, Thiên Kiếm Trận).*
  3. **Hệ Long Tộc (Dragonkin — Phép Rồng):**
     - **Đánh thường:** Bắn Vuốt Rồng / Cầu Lửa tầm trung.
     - **Skill 3 — Long Thần Xung Kích:** Cưỡi Rồng bay lên trời rồi lao thẳng xuống đất, triệu hồi **mưa ảo ảnh Rồng** đâm xuống gây choáng diện rộng.
     - **Ultimate — Long Thần Giáng Thế:** Triệu hồi **3 con Rồng** bay lượn hộ vệ và phun lửa.

---

## 4. Lộ trình triển khai (Milestones)
1. **Phase 1 — Core Prototype (Offline):** Map Voxel + Nhân vật + Di chuyển Mobile + Đấm/Chém VFX + Skill Thiên Thạch (nhảy lên trời, mây tách, thiên thạch rơi) + Susanoo.
2. **Phase 2 — Boss & Skill Nâng Cao:** Thêm Boss Rồng (bay, phun lửa) + bộ skill nâng cao (Thập Tự Trảm, Ảnh Phân Thân Trảm, Thiên Kiếm Trận) + hệ thống máu/sát thương.
3. **Phase 3 — Multiplayer (FishNet):** Đồng bộ di chuyển, chém, VFX, máu cho nhiều người chơi.
4. **Phase 4 — Tối ưu & Build APK:** Chunking map, tối ưu FPS cho điện thoại, đóng gói `.apk`.

---

## 5. Tối ưu Kỹ thuật (Technical & Optimization)
- **Vật lý & Va chạm (Raycast-based):** Hạn chế tối đa `Collider` và `Rigidbody` (tránh nặng PhysX trên Mobile khi đông người). Sử dụng thuật toán **Raycast** để tự xử lý trọng lực, kiểm tra mặt đất (ground check) và va chạm di chuyển/đòn đánh.

---

## 6. Bản đồ (Map Design)
- **Chủ đề:** Đảo bay Voxel trên tầng mây (Floating Sky Island) với ánh sáng hoàng hôn ấm áp, mặt trời vuông và mây khối Voxel.
- **Khu vực Trung tâm (Safe Zone / Spawn / Trade):** Quảng trường tròn với **cây Anh Đào (Sakura) hồng** lớn ở giữa, xung quanh là các lối mòn đất và chòi gỗ có đèn lồng phát sáng (đặt NPC Shop, bảng Trade).
- **Địa hình & Cảnh quan:**
  - Sông/suối chia cắt các khu vực, nối với nhau bằng **cầu gỗ** (có đèn lồng).
  - Vách đá cao với **thác nước** đổ xuống tầng mây, cùng các đảo nhỏ bay lơ lửng xung quanh.
  - Phía sau bản đồ có **cổng hang / đỉnh núi đá** (khu vực PvE / Boss Rồng).
