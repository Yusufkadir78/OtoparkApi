# Otopark Abonelik ve Giriş-Çıkış API — Sözlü Mülakat, Broşür ve Teslim Rehberi

---

## 1. Teslim Kontrol Listesi (Rubrik: 120 Üzerinden 100 Tam Puan)

- [ ] **GitHub Yükleme:** Projeyi GitHub reponuza push edin ve öğretim görevlisini (`maebleme`) **Settings → Collaborators** bölümünden Collaborator olarak ekleyin.
- [ ] **Drive Klasörü:** `API Öğrenci Projeleri` klasörünün altında `[AdınızSoyadınız] [ÖğrenciNo]` formatında klasör oluşturun.
- [ ] **Drive Dosyaları:** `docs/OtoparkApi_Design_Document.docx` (Design Document), `docs/OtoparkApi_Sunum.pptx` (Sunum), gerekirse kısa demo videosu ve broşürü bu klasöre yükleyin.
- [ ] **Kişisel Bilgileri Güncelleme:** Word ve PowerPoint kapak sayfasındaki *"Öğrenci Adı Soyadı / Öğrenci No"* alanını kendi bilgilerinizle doldurun.

---

## 2. Asansör Konuşması (Elevator Pitch — 30 Saniye)

> "Geliştirdiğim **Otopark Abonelik ve Giriş-Çıkış API**, çok katlı otoparklarda araç giriş-çıkışlarını, anlık boş park yeri takibini ve abonelik süreçlerini yöneten yüksek performanslı bir ASP.NET Core 8 Web API uygulamasıdır. En sık sorgulanan boş park yerleri, içerideki araçlar ve aktif abonelikler **Redis** üzerinde önbelleklenirken, herhangi bir değişiklikte **Cache Invalidation** ile verinin bayatlaması engellenir. Güvenlik için **PBKDF2-SHA256** şifre hashleme, **JWT + Logout tabanlı oturum yönetimi** ve **Admin/User rol denetimi** uygulanmıştır. Ayrıca eşzamanlı araç giriş-çıkışlarında aynı park yerinin iki araca verilmesini SQL Transaction, atomik güncelleme ve filtrelenmiş benzersiz indeks ile tamamen engelledim."

---

## 3. Sergi Broşürü İçeriği (Tek Sayfa Özet)

### OTOPARK ABONELİK VE GİRİŞ-ÇIKIŞ API
**Akıllı, Hızlı ve Güvenli Otopark Yönetim Altyapısı**

**Ne Çözer?**
- Otopark giriş-çıkışlarında boş yer karmaşasını ve eşzamanlı çakışmaları ortadan kaldırır.
- Aboneliği bulunan araçları giriş-çıkış anında otomatik tanır.
- Sık sorgulanan boş yer listesini Redis ile milisaniyeler içinde sunar.

**Öne Çıkan Özellikler:**
1. **Gerçek Zamanlı Boş Yer Takibi (Redis Cache):** Kat bazlı anlık boş yerler önbellekten hızlıca sunulur; giriş/çıkış yapıldığı anda önbellek temizlenir.
2. **Eşzamanlılık Koruması:** İki araç aynı anda aynı park yerine girmeye çalışsa bile SQL Transaction + Unique Filtered Index (`[ExitTime] IS NULL`) sayesinde tek araç kabul edilir.
3. **Abonelik Yönetimi:** Kullanıcılara ve araçlara aylık/yıllık/VIP abonelik tanımlama, süre uzatma (`renew`) ve aktif abonelik kontrolü.
4. **Kurumsal Güvenlik:** PBKDF2-SHA256 (100.000 iterasyon) + Salt, sabit zamanlı karşılaştırma (`FixedTimeEquals`), JWT Bearer, `Admin`/`User` rol ayrımı ve `POST /api/Auth/logout` ile oturum iptali.
5. **Veri Güvenliği (Soft Delete):** Hiçbir kayıt veritabanından fiziksel olarak silinmez; geçmiş raporlamalar korunur (`IsActive = false` + EF Core Global Query Filters).

**Teknolojiler:** `.NET 8` • `ASP.NET Core Web API` • `Entity Framework Core` • `SQL Server` • `Redis` • `JWT` • `Swagger/OpenAPI`

---

## 4. Sözlü Mülakat Hazırlığı (40 Puanlık Bölüm)

### Soru 1: *"Bu metodun zaman karmaşıklığı (Big-O) nedir?"*
- **`GET /api/ParkingSpots/available` (Redis Hit):** Redis'ten anahtar ile okuma **$O(1)$** (deserialization ve `zoneId` filtresi için kayıt sayısı $N$ olmak üzere **$O(N)$**).
- **`Plate.Normalize(string plate)`:** Plaka karakterlerini tek geçişte dolaşıp boşlukları temizler → **$O(L)$** ($L$: plaka uzunluğu, pratikte sabit ≈ 8-10 karakter).
- **`POST /api/ParkingSessions/check-in`:** Plaka araması benzersiz B-Tree indeks (`IX_Vehicles_PlateNumber`) üzerinden **$O(\log V)$**, park yeri seçimi indeksli sorgu üzerinden **$O(\log S)$**, `ParkingSession` ekleme ve atomik güncelleme **$O(\log N)$**.
- **`ITokenSessionService.IsRevokedAsync(jti)`:** Bellek içi `ConcurrentDictionary` ve Redis key lookup → **$O(1)$**.

### Soru 2: *"Bu kodu yazarken neden 'Update' yerine 'Insert' kullandınız (veya tam tersi)?"*
- **Araç Girişinde (`check-in`) neden `Insert`?** Her giriş-çıkış ayrı bir tarihçedir (denetim/raporlama/abonelik analizi için geçmiş kayıtlar saklanmalıdır). Bu yüzden yeni bir `ParkingSession` satırı **Insert** edilir; otopark yerinin anlık durumu ise `ParkingSpot.IsOccupied = true` ile **Update** edilir.
- **Araç Çıkışında (`check-out`) neden `Update`?** Açık olan `ParkingSession` kaydı silinmez, `ExitTime = DateTime.UtcNow` alanıyla **Update** edilerek kapatılır ve ilgili `ParkingSpot.IsOccupied = false` yapılır.
- **Silme İşlemlerinde neden `Remove` yerine `Update` (Soft Delete)?** Fiziksel silme (`DELETE`) geçmiş park oturumlarını ve yabancı anahtar (`Foreign Key`) bütünlüğünü bozar. `IsActive = false` ile Soft Delete yapıp `AppDbContext.OnModelCreating` içindeki **Global Query Filter** (`HasQueryFilter(x => x.IsActive)`) ile pasif kayıtları sorgulardan otomatik gizliyoruz.

### Soru 3: *"Veritabanına yaptığınız sorguyu hızlandırma yöntemi var mı?"*
Evet, projede 5 somut optimizasyon uygulanmıştır:
1. **Redis Önbellekleme (Caching):** En sık okunan `/api/ParkingSpots/available`, `/api/ParkingSessions/active` ve `/api/Subscriptions/active` uç noktaları Redis'te tutulur; SQL Server'a hiç gitmeden yanıt döner.
2. **DTO Projeksiyonu (`Select(ToDto)`):** Tüm tablo sütunlarını çekip bellekte dönüştürmek yerine SQL seviyesinde yalnızca gereken sütunlar (`SELECT Id, SpotCode, ...`) çekilir.
3. **`AsNoTracking()`:** Salt-okunur tüm `GET` sorgularında EF Core Change Tracker devre dışı bırakılarak RAM ve CPU kullanımı düşürülür.
4. **Veritabanı İndeksleri:**
   - `Vehicles.PlateNumber` üzerinde **Unique Index** (`IX_Vehicles_PlateNumber`),
   - `ParkingSessions.ParkingSpotId` üzerinde **Filtered Unique Index** (`WHERE [ExitTime] IS NULL`),
   - Foreign key sütunları (`ParkingZoneId`, `VehicleId`, `UserId`) üzerinde **Non-Clustered Index**.
5. **Atomik `ExecuteUpdateAsync`:** Varlıkları önce belleğe yükleyip sonra `SaveChangesAsync` ile güncellemek yerine tek SQL `UPDATE` komutu ile hem ağ gidiş-gelişi azaltılır hem de yarış koşulları (race condition) önlenir.

### Soru 4: *"Şifreleri neden düz metin saklamadınız? `PasswordHasher` nasıl çalışır?"*
- Düz metin veya düz SHA-256 rainbow-table/brute-force saldırılarına açıktır.
- Projede ders altyapısındaki `IPasswordHasher` ile her kullanıcıya özel 16 byte rastgele **Salt** üretilir ve **PBKDF2-SHA256 (100.000 iterasyon)** ile 32 byte **Hash** hesaplanır.
- Doğrulama sırasında `SequenceEqual` yerine **`CryptographicOperations.FixedTimeEquals`** kullanılarak zamanlama saldırısı (timing attack) önlenir.

### Soru 5: *"JWT stateless olduğu halde Session (Oturum) yönetimini nasıl sağladınız?"*
- `JwtTokenHelper` her token'a benzersiz bir **`jti` (JWT ID)** ekler.
- Kullanıcı `POST /api/Auth/logout` çağırdığında `ITokenSessionService` bu `jti` değerini token'ın kalan süresi boyunca Redis + bellek iptal listesine yazar.
- `Program.cs` içindeki `JwtBearerEvents.OnTokenValidated` olayı her istekte bu `jti` değerini kontrol eder; çıkış yapılmış token tekrar kullanılırsa anında `401 Unauthorized` döner.

### Soru 6: *"Redis sunucusu kapanırsa API çöker mi?"*
- Hayır. `Services/CacheService.cs` (`RedisCacheService`) tüm Redis çağrılarını yakalayıp uyarı loglar ve otomatik olarak **SQL Server** üzerinden yanıt verir. Ayrıca `AbortOnConnectFail = false` ve `1000ms` timeout sayesinde istekler kilitlenmez.

### Soru 7: *"Neden Entity sınıflarını doğrudan Controller'dan döndürmediniz?"*
- Entity'leri doğrudan döndürmek:
  1. `PasswordHash` / `PasswordSalt` gibi hassas alanların dışarı sızmasına (over-exposure),
  2. İstemcinin `Role = "Admin"` veya `IsActive` gibi alanları manipüle etmesine (over-posting),
  3. Navigation property döngüleriyle JSON serileştirme hatalarına yol açar.
- Bu nedenle her tablo için `InsertDto`, `UpdateDto` ve `GetDto` tanımlanmış, ayrıca `ReferenceHandler.IgnoreCycles` eklenmiştir.
