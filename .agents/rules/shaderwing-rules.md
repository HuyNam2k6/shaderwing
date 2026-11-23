---
trigger: always_on
description: Quy tắc bắt buộc cho dự án Unity 3D Shaderwing (ngôn ngữ tiếng Việt, chất lượng tối đa, kiến trúc 100% Procedural Code, New Input System, Raycast Physics, kiểm tra biên dịch).
---

# Quy Tắc Dự Án Shaderwing

## 1. Ngôn Ngữ Giao Tiếp (Bắt Buộc Tuyệt Đối)
- **Mọi câu trả lời cho người dùng PHẢI sử dụng 100% tiếng Việt**, tuyệt đối không được trả lời bằng bất kỳ ngôn ngữ nào khác (trừ tên file, đường dẫn, tên hàm/biến/shader hoặc câu lệnh kỹ thuật bắt buộc giữ nguyên).

## 2. Chất Lượng & Mức Độ Chỉn Chu
- **Đừng sợ tốn thời gian**: luôn ưu tiên làm ra kết quả **đẹp nhất, chi tiết nhất và tốt nhất** cả về mặt thẩm mỹ (ánh sáng, bố cục, tỷ lệ, shader, VFX) lẫn kỹ thuật (mượt mà, sạch lỗi, dễ bảo trì).
- Không làm qua loa, không cắt giảm chi tiết khi có thể làm đẹp và hợp lý hơn trong ngân sách hiệu năng của game.

## 3. Kiến Trúc & Công Nghệ Dự Án (`d:\Unity\shaderwing`)
- **Engine & Pipeline**: Unity `6000.4.6f1`, URP `17.4.0`.
- **100% Procedural Code**: Toàn bộ bản đồ, kiến trúc, nhân vật, quái, VFX và hoạt ảnh được sinh bằng code C# / Shader (phong cách Voxel / Blocky kết hợp Shader phát sáng & VFX mượt).
- **Input System**: Dự án bật `activeInputHandler: 1` (**chỉ dùng New Input System**). Tuyệt đối không dùng `UnityEngine.Input` cũ; luôn dùng `UnityEngine.InputSystem` (`Keyboard.current`, `Mouse.current`, `Touchscreen.current`).
- **Vật lý & Hiệu năng Mobile**:
  - Ưu tiên vật lý **Raycast** cho di chuyển/va chạm nhân vật & quái; hạn chế tối đa `Rigidbody`/`Collider` thừa.
  - Không gắn `MeshCollider` lên lá cây, hoa cỏ, dây rủ trang trí (`SakuraLeaf*`, `VineGreen`, `Flower*`, `Cloud*`, `Water*`), nhưng luôn đảm bảo địa hình, thân cây, rễ, công trình và vật cản cứng có collider đầy đủ để không bị đi xuyên.
  - Mọi object sinh ra trong script `[ExecuteAlways]` phải gắn `HideFlags.DontSave` và bảo vệ `UnityEditor.Selection` trước khi `DestroyImmediate` để tránh lỗi Inspector trong Unity Editor.

## 4. Kiểm Tra Biên Dịch & Dọn Dẹp
- Trước khi bàn giao bất kỳ thay đổi code C# nào, **luôn chạy kiểm tra biên dịch** `Assembly-CSharp.dll` bằng trình biên dịch Roslyn của Unity `6000.4.6f1` để xác nhận **0 lỗi biên dịch**.
- Sau khi kiểm tra xong, **luôn xóa sạch thư mục tạm `Temp\VerifyBuild`**.

## 5. Bảo Mật & Git
- Repository `HuyNam2k6/shaderwing` là **Private** — không bao giờ đẩy mã nguồn lên repository công khai.
- Không tự ý `git commit` hay `git push` nếu người dùng chưa yêu cầu.
