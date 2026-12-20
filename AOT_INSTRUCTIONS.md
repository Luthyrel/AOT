# Attack on Titan: Shiganshina — Kalıcı Geliştirme Kuralları

Bu proje üzerinde çalışırken aşağıdaki kurallar her görevde zorunludur.

## 1. Mevcut sistemleri koru
- Çalışan hiçbir özelliği, kullanıcı açıkça istemediği sürece kaldırma, değiştirme veya devre dışı bırakma.
- Yeni bir özellik eklerken mevcut özelliklerin çalışma mantığını bozma.
- Bir özelliği düzeltirken ilgisiz sistemlere müdahale etme.
- Gereksiz refactor, kod temizliği veya mimari değişiklik yapma.
- Bir değişiklik başka bir sistemi etkileyebilecekse önce etkisini incele ve mümkün olduğunca izole çözüm uygula.

## 2. İstenen kapsamın dışına çıkma
- Yalnızca son istekte belirtilen işi yap.
- Kullanıcının istemediği iyileştirmeleri, animasyonları, mekanikleri veya değişiklikleri kendiliğinden ekleme.
- Mevcut değerleri, kontrolleri, fizik hesaplamalarını ve davranışları gerekmedikçe değiştirme.
- Bir özelliğin yalnızca görsel kısmı isteniyorsa oyun mekaniğine müdahale etme.

## 3. Multiplayer ve Solo uyumluluğu
- Yeni değişiklikler Host ve Join tarafında doğru çalışmalı.
- NetworkVariable, RPC, sahiplik ve senkronizasyon mantığını gereksiz yere değiştirme.
- Multiplayer için yapılan değişiklikler Solo modunu bozmamalı.
- Solo için yapılan değişiklikler Multiplayer sistemini bozmamalı.
- Mevcut Relay, Lobby, oyuncu spawn, Titan AI ve hasar sistemlerini koru.

## 4. Unity çalışma kuralları
- Unity Editor GUI, Computer Use veya GUI otomasyonu kullanma.
- Doğrudan proje dosyaları ve kod üzerinden çalış.
- Kullanıcı Unity Editor ve Build testlerini kendisi yapacak.
- Gerçekten çalıştırmadığın testleri yapılmış gibi gösterme.
- Gereksiz Debug.Log veya runtime log ekleme.
- Yeni paket veya bağımlılık eklemekten kaçın.

## 5. Değişiklik öncesi kontrol
Her görevden önce:
1. İlgili kodu ve bileşenlerin birbirleriyle ilişkisini incele.
2. İstenen davranışın mevcut sistemde nasıl çalıştığını belirle.
3. Değişiklikten etkilenebilecek diğer sistemleri tespit et.
4. En küçük ve en güvenli değişikliği planla.
5. Mevcut çalışan davranışları koruyacak şekilde uygula.

## 6. Değişiklik sonrası kontrol
- Değiştirdiğin dosyaları kontrol et.
- İlgisiz dosyaların değişmediğini doğrula.
- Mevcut özelliklerin yanlışlıkla silinmediğini veya devre dışı bırakılmadığını kontrol et.
- Mümkünse derleme ve statik kontrolleri yap.
- Test edilmemiş özellikleri açıkça belirt.

## 7. Git ve geri alınabilirlik
- Kullanıcının mevcut değişikliklerini asla silme veya üzerine yazma.
- Kullanıcıdan izin almadan git reset, git checkout ile değişiklikleri geri alma, git clean veya zorla commit/push işlemleri yapma.
- Görev öncesi ve sonrası git diff kontrolü yap.
- Yalnızca kendi yaptığın değişiklikleri raporla.

## 8. Görev raporu
Her görev sonunda kısa şekilde belirt:
- Neler değiştirildi?
- Hangi dosyalar değiştirildi?
- Hangi mevcut sistemlere dokunuldu?
- Neler özellikle korundu?
- Hangi testler gerçekten yapıldı?
- Kullanıcının Unity'de test etmesi gereken noktalar neler?

**EN ÖNEMLİ KURAL:** Kullanıcının istediği yeni özelliği eklemek, mevcut çalışan özellikleri bozma izni vermez. Emin olmadığın bir davranışı değiştirmek yerine mevcut davranışı koru ve yalnızca gerekli değişikliği yap.