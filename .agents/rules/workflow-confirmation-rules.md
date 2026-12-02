---
trigger: always_on
description: Quy tắc giao tiếp tiếng Việt khi người dùng nhập tiếng Anh, bắt buộc xác nhận lại ý hiểu trước khi code để tiết kiệm token, và luôn ưu tiên chất lượng tối đa.
---

# Quy Tắc Giao Tiếp & Xác Nhận Trước Khi Code

## 1. Ngôn Ngữ Giao Tiếp (Bắt Buộc Tuyệt Đối)
- Người dùng sẽ giao tiếp và ra lệnh bằng **tiếng Anh**.
- **Mọi câu trả lời, giải thích, tóm tắt và câu hỏi xác nhận của AI PHẢI sử dụng 100% tiếng Việt** (chỉ giữ nguyên tên file, đường dẫn, tên hàm/biến/shader hoặc câu lệnh kỹ thuật bắt buộc).

## 2. Xác Nhận Ý Hiểu Trước Khi Code (Bắt Buộc — Tránh Lãng Phí Token)
- Sau khi người dùng gửi một yêu cầu/lệnh bằng tiếng Anh, **TUYỆT ĐỐI KHÔNG được phép tự ý viết code, chỉnh sửa file, tạo asset hay chạy lệnh thay đổi dự án ngay lập tức**.
- Bắt buộc phải thực hiện đúng quy trình sau trước khi code:
  1. Dịch và tóm tắt lại rõ ràng bằng **tiếng Việt** những gì bạn hiểu từ yêu cầu tiếng Anh của người dùng (kèm hướng xử lý ngắn gọn nếu cần).
  2. Hỏi lại người dùng để xác nhận: **"Tôi hiểu ý bạn như trên có đúng không để tôi bắt đầu code?"**
  3. **Dừng lại và chờ người dùng xác nhận**. Chỉ khi người dùng đồng ý/chốt thì mới được bắt đầu thực hiện code.

## 3. Chất Lượng Tối Đa — Đừng Sợ Tốn Thời Gian
- Khi đã được người dùng xác nhận triển khai, **luôn nỗ lực làm ra kết quả tốt nhất, đẹp nhất, chi tiết và chỉn chu nhất** — đừng sợ tốn thời gian.
- Không làm qua loa, không cắt xén chất lượng; luôn kiểm tra kỹ lỗi và cảnh báo trước khi bàn giao.
