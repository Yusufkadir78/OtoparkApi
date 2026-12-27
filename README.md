# Otopark Abonelik ve Giriş-Çıkış API (`OtoparkApi`)

**Uygulama Programı Arayüzü (API) Dersi Dönem Projesi — Proje No: 21**

ASP.NET Core 8 Web API, Entity Framework Core (Code-First / SQL Server), PBKDF2 + JWT Kimlik Doğrulama & Oturum (Session) Yönetimi, Rol Tabanlı Yetkilendirme (`Admin` / `User`), Soft Delete ve Redis Önbellekleme (Cache Invalidation + Dayanıklı Fallback) mimarisi ile geliştirilmiş RESTful otopark yönetim sistemidir.

---

## Teknoloji Yığını

| Katman | Teknoloji |
|---|---|
| Framework & Dil | C# / .NET 8 (ASP.NET Core Web API) |
| ORM & Veritabanı | Entity Framework Core 8.0.15 + SQL Server (LocalDB) |
| Güvenlik & Oturum | PBKDF2-SHA256 (`IPasswordHasher`, 100.000 iterasyon, sabit zamanlı doğrulama), JWT Bearer (`JwtTokenHelper`), `jti` tabanlı Logout/Revocation (`ITokenSessionService`) |
| Önbellekleme | Redis (`StackExchange.Redis` / `IDistributedCache` + dayanıklı `ICacheService` sarmalayıcısı) |
| API Dokümantasyonu | Swagger / OpenAPI (Bearer JWT entegrasyonlu) |

---

## Klasör Yapısı

```text
OtoparkApi-main/
├── Controllers/
│   ├── AuthController.cs             # SignUp, Login, Me, Logout (JWT Session)
│   ├── UsersController.cs            # Admin kullanıcı listeleme, rol güncelleme, soft delete
│   ├── ParkingZonesController.cs     # Kat/Bölge CRUD + Soft Delete + Cache Invalidation
│   ├── ParkingSpotsController.cs     # Park yeri CRUD, Redis boş yer listesi, toggle-occupied
│   ├── VehiclesController.cs         # Araç CRUD, plaka normalizasyonu, aktif park durumu
│   ├── ParkingSessionsController.cs  # Check-in, Check-out, yer değiştirme (transaction + atomik kilit)
│   └── SubscriptionsController.cs    # Abonelik CRUD, yenileme (renew), Redis aktif abonelik listesi
├── Data/
│   ├── AppDbContext.cs               # EF Core ilişkiler, Global Query Filters (Soft Delete), indeksler
│   └── Helpers.cs                    # CacheKeys ve Plate.Normalize
├── Dtos/                             # Her tablo için InsertDto, UpdateDto, GetDto (+ özel DTO'lar)
├── Helpers/
│   ├── PasswordHasher.cs             # PBKDF2-SHA256 + FixedTimeEquals (BMYO ders altyapısı)
│   └── JwtTokenHelper.cs             # JWT token üretimi (jti + rol + süre)
├── Migrations/                       # Code-First SQL Server migration geçmişi
├── Models/                           # User, ParkingZone, ParkingSpot, Vehicle, ParkingSession, Subscription
├── Services/
│   ├── CacheService.cs               # Redis okuma/yazma/temizleme + SQL Server fallback
│   ├── TokenSessionService.cs        # Logout edilen JWT token'ları iptal listesinde takip eder
│   └── ParkingFeeCalculator.cs       # O(1) park süresi ve tarife/abonelik ücret hesaplayıcı
├── docs/                             # Design Document (.docx), Sunum (.pptx), Mülakat & Broşür Rehberi
└── Program.cs                        # DI kayıtları, otomatik migration, JWT, Redis, Swagger, ProblemDetails
```

---

## Kurulum ve Çalıştırma

### Ön Koşullar
- .NET 8 SDK (veya .NET 9 SDK — `global.json` uyumludur)
- SQL Server LocalDB (`(localdb)\mssqllocaldb`)
- Redis (`localhost:6379`) — *Opsiyoneldir; Redis kapalıysa API hata vermeden SQL Server üzerinden çalışmaya devam eder.*

### Çalıştırma Adımları

```powershell
dotnet restore
dotnet build --configuration Release
dotnet run
```

Uygulama açıldığında bekleyen EF Core Code-First migration'ları otomatik olarak `OtoparkDb` veritabanına uygular ve Swagger arayüzünü açar:
- **HTTPS:** `https://localhost:7002/swagger`
- **HTTP:** `http://localhost:5017/swagger`

---

## Temel API Uç Noktaları

| Controller | Metot & Yol | Yetki | Açıklama |
|---|---|---|---|
| **Auth** | `POST /api/Auth/signup` & `login` | Açık | Kayıt (PBKDF2-SHA256) ve giriş (JWT + `jti`) |
| **Auth** | `GET /api/Auth/me` & `POST /logout` | JWT | Aktif oturum bilgisi ve oturumu kapatma |
| **Auth** | `PUT /api/Auth/change-password` | JWT | Giriş yapmış kullanıcının şifresini güvenli güncelleme |
| **Users** | `GET / PUT / DELETE /api/Users` | Admin | Kullanıcı yönetimi (son Admin koruma + Soft Delete) |
| **Users** | `PUT /api/Users/{id}/role` | Admin | Kullanıcının yalnızca rolünü (`Admin`/`User`) değiştirme |
| **ParkingZones** | `GET /api/ParkingZones` | Açık | **Redis Cache** destekli kat/bölge doluluk özeti (`Total`/`Occupied`/`Available`) |
| **ParkingZones** | `POST / PUT / DELETE /api/ParkingZones` | Admin | Kat/bölge ekleme, güncelleme (güncel özet döner), Soft Delete |
| **ParkingSpots** | `GET /api/ParkingSpots/available` | Açık | **Redis Cache** destekli anlık boş park yerleri (`?zoneId=`) |
| **ParkingSpots** | `PUT /api/ParkingSpots/{id}/status` | Admin | İdempotent özel `HttpPut`: Park yerini açıkça dolu (`true`) / boş (`false`) yapma |
| **ParkingSpots** | `PUT /api/ParkingSpots/{id}/toggle-occupied` | Admin | Özel `HttpPut`: Park yeri durumunu tersine çevirme |
| **Vehicles** | `GET / POST / PUT / DELETE /api/Vehicles` | JWT / Admin | Araç CRUD, plaka normalizasyonu, sahiplik + abonelik + park durumu |
| **Vehicles** | `PUT /api/Vehicles/{id}/owner` | Admin | Özel `HttpPut`: Araç sahibini atama/değiştirme/kaldırma |
| **ParkingSessions** | `GET /api/ParkingSessions/active` | JWT | **Redis Cache** destekli içerideki aktif araçlar (süre + ücret dahil) |
| **ParkingSessions** | `POST /api/ParkingSessions/check-in` | JWT | Araç girişi (otomatik/seçili boş yer, transaction + atomik kilit) |
| **ParkingSessions** | `PUT /api/ParkingSessions/check-out` & `/{id}/check-out` | JWT | Plaka veya Oturum ID ile atomik çıkış + süre/ücret hesaplama |
| **ParkingSessions** | `PUT / DELETE /api/ParkingSessions/{id}` | Admin | Aracı başka park yerine atomik taşıma / oturumu Soft Delete |
| **Subscriptions** | `GET /api/Subscriptions/active` & `/my` | JWT | **Redis Cache** destekli aktif abonelikler (`RemainingDays` dahil) |
| **Subscriptions** | `POST / PUT / DELETE /api/Subscriptions` | Admin | Abonelik CRUD + Soft Delete |
| **Subscriptions** | `PUT /api/Subscriptions/{id}/renew` & `/cancel` | Admin | Özel `HttpPut`: Aboneliği ay bazlı uzatma veya derhal sonlandırma |

---

## Teslim Dokümanları (`docs/`)

- [OtoparkApi_Design_Document.docx](docs/OtoparkApi_Design_Document.docx) — Proje Tasarım Dokümanı (Word)
- [OtoparkApi_Sunum.pptx](docs/OtoparkApi_Sunum.pptx) — Proje Sunumu (PowerPoint)
- [Mulakat_ve_Brosur_Rehberi.md](docs/Mulakat_ve_Brosur_Rehberi.md) — Sözlü Mülakat Hazırlığı, Asansör Konuşması ve Sergi Broşürü
