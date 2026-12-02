using AirConServicingManagementSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace AirConServicingManagementSystem.Controllers
{
    public class SystemAdminController : Controller
    {
        private readonly DBContext _context;

        public SystemAdminController(DBContext context) => _context = context;

        private bool IsAuth() =>
            HttpContext.Session.GetInt32("SystemAdminId") != null &&
            HttpContext.Session.GetString("UserRole") == "SystemAdmin";

        private IActionResult? Guard() =>
            IsAuth() ? null : RedirectToAction("SystemAdminLogin", "Login");

        public async Task<IActionResult> Dashboard()
        {
            if (Guard() is { } r) return r;

            ViewBag.TotalShops = await _context.Shops.CountAsync(s => !s.IsDeleted);
            ViewBag.ActiveShops = await _context.Shops.CountAsync(s => !s.IsDeleted && s.IsActive);
            ViewBag.SuspendedShops = await _context.Shops.CountAsync(s => !s.IsDeleted && !s.IsActive);
            ViewBag.TotalShopAdmins = await _context.Users.CountAsync(u => u.Role == "ShopAdmin" && u.IsDeleted != true);
            ViewBag.TotalTechnicians = await _context.Technicians.CountAsync(t => !t.IsDeleted);
            ViewBag.TotalCustomers = await _context.Customers.CountAsync();
            ViewBag.TotalAppointments = await _context.Appointments.CountAsync();
            ViewBag.TotalGroups = await _context.TechnicianGroups.CountAsync(g => !g.IsDeleted);

            ViewBag.RecentShops = await _context.Shops
                .Where(s => !s.IsDeleted).OrderByDescending(s => s.CreatedAt).Take(5).ToListAsync();

            ViewBag.RecentLogs = await _context.ActivityLogs
                .Where(l => l.Role == "SystemAdmin" || l.Role == "ShopAdmin")
                .OrderByDescending(l => l.CreatedAt).Take(10).ToListAsync();

            return View();
        }
        public async Task<IActionResult> Shops(string? search, string? status)
        {
            if (Guard() is { } r) return r;

            var q = _context.Shops.Where(s => !s.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(s => s.ShopName.Contains(search) ||
                                 (s.OwnerName != null && s.OwnerName.Contains(search)) ||
                                 (s.PhoneNumber != null && s.PhoneNumber.Contains(search)));

            if (status == "active") q = q.Where(s => s.IsActive);
            else if (status == "suspended") q = q.Where(s => !s.IsActive);

            ViewBag.Search = search;
            ViewBag.Status = status;
            return View(await q.OrderByDescending(s => s.CreatedAt).ToListAsync());
        }

        [HttpGet]
        public IActionResult CreateShop() => Guard() ?? View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateShop(
            string shopName, string? ownerName, string? phoneNumber, string? email, string? address,
            string adminUsername, string adminPassword, string? confirmPassword)
        {
            if (Guard() is { } r) return r;

            if (string.IsNullOrWhiteSpace(shopName) || string.IsNullOrWhiteSpace(adminUsername) ||
                string.IsNullOrWhiteSpace(adminPassword))
            {
                ViewBag.Error = "Shop Name, Admin Username and Password are required.";
                return View();
            }

            if (adminPassword != confirmPassword)
            {
                ViewBag.Error = "Passwords do not match.";
                return View();
            }

            if (adminPassword.Length < 6)
            {
                ViewBag.Error = "Password must be at least 6 characters.";
                return View();
            }

            if (await _context.Users.AnyAsync(u => u.Username == adminUsername))
            {
                ViewBag.Error = "Username already exists.";
                return View();
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var shop = new Shop
                {
                    ShopName = shopName.Trim(),
                    OwnerName = ownerName?.Trim(),
                    PhoneNumber = phoneNumber?.Trim(),
                    Email = email?.Trim(),
                    Address = address?.Trim(),
                    IsActive = true,
                    IsDeleted = false,
                    CreatedAt = DateTime.Now
                };
                _context.Shops.Add(shop);
                await _context.SaveChangesAsync();

                _context.Users.Add(new User
                {
                    Username = adminUsername.Trim(),
                    PasswordHash = Hash(adminPassword),
                    Role = "ShopAdmin",
                    ShopId = shop.ShopId,
                    IsActive = true,
                    IsDeleted = false,
                    CreatedAt = DateTime.Now
                });
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await Log("CreateShop", $"Created shop '{shop.ShopName}' with admin '{adminUsername}'.");
                TempData["Success"] = $"Shop '{shop.ShopName}' created successfully.";
                return RedirectToAction(nameof(Shops));
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                ViewBag.Error = "Error: " + ex.Message;
                return View();
            }
        }
        public async Task<IActionResult> ShopDetails(int id)
        {
            if (Guard() is { } r) return r;

            var shop = await _context.Shops
                .Include(s => s.Users)
                .Include(s => s.Technicians).ThenInclude(t => t.Group)
                .Include(s => s.TechnicianGroups)
                .FirstOrDefaultAsync(s => s.ShopId == id && !s.IsDeleted);

            if (shop == null) return NotFound();

            ViewBag.CustomerCount = await _context.Customers.CountAsync(c => c.ShopId == id);
            ViewBag.AppointmentCount = await _context.Appointments.CountAsync(a => a.ShopId == id);
            ViewBag.ServiceRecordCount = await _context.ServiceRecords.CountAsync(sr => sr.ShopId == id);
            return View(shop);
        }

        [HttpGet]
        public async Task<IActionResult> EditShop(int id)
        {
            if (Guard() is { } r) return r;
            var shop = await _context.Shops.FirstOrDefaultAsync(s => s.ShopId == id && !s.IsDeleted);
            return shop == null ? NotFound() : View(shop);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditShop(int id, string shopName, string? ownerName,
            string? phoneNumber, string? email, string? address)
        {
            if (Guard() is { } r) return r;

            var shop = await _context.Shops.FirstOrDefaultAsync(s => s.ShopId == id && !s.IsDeleted);
            if (shop == null) return NotFound();

            if (string.IsNullOrWhiteSpace(shopName))
            {
                ViewBag.Error = "Shop Name is required.";
                return View(shop);
            }

            shop.ShopName = shopName.Trim();
            shop.OwnerName = ownerName?.Trim();
            shop.PhoneNumber = phoneNumber?.Trim();
            shop.Email = email?.Trim();
            shop.Address = address?.Trim();
            shop.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("EditShop", $"Edited shop '{shop.ShopName}' (Id={id}).");
            TempData["Success"] = "Shop updated.";
            return RedirectToAction(nameof(ShopDetails), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleShopActive(int id)
        {
            if (Guard() is { } r) return r;

            var shop = await _context.Shops.FirstOrDefaultAsync(s => s.ShopId == id && !s.IsDeleted);
            if (shop == null) return NotFound();

            shop.IsActive = !shop.IsActive;
            shop.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("ToggleShop", $"Shop '{shop.ShopName}' → {(shop.IsActive ? "Active" : "Suspended")}.");
            TempData["Success"] = $"Shop '{shop.ShopName}' is now {(shop.IsActive ? "Active" : "Suspended")}.";
            return RedirectToAction(nameof(Shops));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteShop(int id)
        {
            if (Guard() is { } r) return r;

            var shop = await _context.Shops.FirstOrDefaultAsync(s => s.ShopId == id && !s.IsDeleted);
            if (shop == null) return NotFound();

            shop.IsDeleted = true;
            shop.DeletedAt = DateTime.Now;
            shop.IsActive = false;

            var users = await _context.Users.Where(u => u.ShopId == id).ToListAsync();
            users.ForEach(u => { u.IsActive = false; u.IsDeleted = true; u.DeletedAt = DateTime.Now; });

            await _context.SaveChangesAsync();
            await Log("DeleteShop", $"Deleted shop '{shop.ShopName}' (Id={id}).");
            TempData["Success"] = $"Shop '{shop.ShopName}' deleted.";
            return RedirectToAction(nameof(Shops));
        }
        public async Task<IActionResult> ShopAdmins(string? search)
        {
            if (Guard() is { } r) return r;

            var q = _context.Users.Include(u => u.Shop)
                .Where(u => u.Role == "ShopAdmin" && u.IsDeleted != true);

            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(u => u.Username.Contains(search));

            ViewBag.Search = search;
            return View(await q.OrderBy(u => u.Shop!.ShopName).ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> CreateShopAdmin()
        {
            if (Guard() is { } r) return r;
            ViewBag.Shops = await _context.Shops
                .Where(s => !s.IsDeleted && s.IsActive)
                .OrderBy(s => s.ShopName).ToListAsync();
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateShopAdmin(int shopId, string username,
            string password, string? confirmPassword)
        {
            if (Guard() is { } r) return r;

            ViewBag.Shops = await _context.Shops
                .Where(s => !s.IsDeleted && s.IsActive)
                .OrderBy(s => s.ShopName).ToListAsync();

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Username and Password are required.";
                return View();
            }
            if (password != confirmPassword) { ViewBag.Error = "Passwords do not match."; return View(); }
            if (password.Length < 6) { ViewBag.Error = "Password must be at least 6 characters."; return View(); }
            if (await _context.Users.AnyAsync(u => u.Username == username))
            { ViewBag.Error = "Username already exists."; return View(); }

            var shop = await _context.Shops.FirstOrDefaultAsync(s => s.ShopId == shopId && !s.IsDeleted);
            if (shop == null) { ViewBag.Error = "Invalid shop."; return View(); }

            _context.Users.Add(new User
            {
                Username = username.Trim(),
                PasswordHash = Hash(password),
                Role = "ShopAdmin",
                ShopId = shopId,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            await Log("CreateShopAdmin", $"Created ShopAdmin '{username}' for shop '{shop.ShopName}'.");
            TempData["Success"] = $"ShopAdmin '{username}' created for '{shop.ShopName}'.";
            return RedirectToAction(nameof(ShopAdmins));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetAdminPassword(int userId, string newPassword)
        {
            if (Guard() is { } r) return r;

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                TempData["Error"] = "Password must be at least 6 characters.";
                return RedirectToAction(nameof(ShopAdmins));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && u.Role == "ShopAdmin");
            if (user == null) { TempData["Error"] = "User not found."; return RedirectToAction(nameof(ShopAdmins)); }

            user.PasswordHash = Hash(newPassword);
            user.PasswordResetAt = DateTime.Now;
            user.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("ResetAdminPassword", $"Reset password for '{user.Username}'.");
            TempData["Success"] = $"Password reset for '{user.Username}'.";
            return RedirectToAction(nameof(ShopAdmins));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleAdminActive(int userId)
        {
            if (Guard() is { } r) return r;

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && u.Role == "ShopAdmin");
            if (user == null) return NotFound();

            user.IsActive = !(user.IsActive ?? false);
            user.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("ToggleAdmin", $"ShopAdmin '{user.Username}' → {(user.IsActive == true ? "Active" : "Inactive")}.");
            TempData["Success"] = $"'{user.Username}' is now {(user.IsActive == true ? "Active" : "Inactive")}.";
            return RedirectToAction(nameof(ShopAdmins));
        }
        public async Task<IActionResult> Technicians(int? shopId, string? search)
        {
            if (Guard() is { } r) return r;

            var q = _context.Technicians.Include(t => t.Shop).Include(t => t.Group)
                .Where(t => !t.IsDeleted);

            if (shopId != null) q = q.Where(t => t.ShopId == shopId);
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(t => t.Name.Contains(search) || t.PhoneNumber.Contains(search));

            ViewBag.Shops = await _context.Shops
                .Where(s => !s.IsDeleted).OrderBy(s => s.ShopName).ToListAsync();
            ViewBag.ShopId = shopId;
            ViewBag.Search = search;
            return View(await q.OrderBy(t => t.Shop!.ShopName).ThenBy(t => t.Name).ToListAsync());
        }
        public async Task<IActionResult> ActivityLogs(string? role, string? action,
            DateTime? from, DateTime? to, string? search)
        {
            if (Guard() is { } r) return r;

            var q = _context.ActivityLogs.AsQueryable();

            if (!string.IsNullOrWhiteSpace(role)) q = q.Where(l => l.Role == role);
            if (!string.IsNullOrWhiteSpace(action)) q = q.Where(l => l.Action == action);
            if (from != null) q = q.Where(l => l.CreatedAt >= from);
            if (to != null) q = q.Where(l => l.CreatedAt <= to.Value.AddDays(1));
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(l => (l.Username != null && l.Username.Contains(search)) ||
                                 (l.Description != null && l.Description.Contains(search)));

            ViewBag.Role = role;
            ViewBag.Action = action;
            ViewBag.From = from;
            ViewBag.To = to;
            ViewBag.Search = search;
            ViewBag.Roles = await _context.ActivityLogs
                .Where(l => l.Role != null).Select(l => l.Role!).Distinct().ToListAsync();
            ViewBag.Actions = await _context.ActivityLogs
                .Where(l => l.Action != null).Select(l => l.Action!).Distinct().ToListAsync();

            return View(await q.OrderByDescending(l => l.CreatedAt).Take(500).ToListAsync());
        }
        public async Task<IActionResult> Statistics()
        {
            if (Guard() is { } r) return r;

            ViewBag.TotalShops = await _context.Shops.CountAsync(s => !s.IsDeleted);
            ViewBag.TotalUsers = await _context.Users.CountAsync(u => u.IsDeleted != true);
            ViewBag.TotalTechnicians = await _context.Technicians.CountAsync(t => !t.IsDeleted);
            ViewBag.TotalCustomers = await _context.Customers.CountAsync();
            ViewBag.TotalAppointments = await _context.Appointments.CountAsync();
            ViewBag.TotalServiceRecords = await _context.ServiceRecords.CountAsync();
            ViewBag.TotalRevenue = await _context.Payments
                .Where(p => p.PaymentStatus == "Paid")
                .SumAsync(p => (decimal?)p.Amount) ?? 0;

            ViewBag.ShopStats = await _context.Shops
                .Where(s => !s.IsDeleted)
                .Select(s => new
                {
                    s.ShopId,
                    s.ShopName,
                    s.IsActive,
                    TechCount = _context.Technicians.Count(t => t.ShopId == s.ShopId && !t.IsDeleted),
                    AdminCount = _context.Users.Count(u => u.ShopId == s.ShopId && u.Role == "ShopAdmin" && u.IsDeleted != true),
                    CustomerCount = _context.Customers.Count(c => c.ShopId == s.ShopId),
                    AppointmentCount = _context.Appointments.Count(a => a.ShopId == s.ShopId)
                    //Revenue = _context.Payments
                    //    .Where(p => p.Appointment!.ShopId == s.ShopId && p.PaymentStatus == "Paid")
                    //    .Sum(p => (decimal?)p.Amount) ?? 0
                })
                //.OrderByDescending(x => x.Revenue)
                .ToListAsync();

            return View();
        }

        [HttpGet]
        public IActionResult ChangePassword() => Guard() ?? View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string oldPassword, string newPassword, string confirmPassword)
        {
            if (Guard() is { } r) return r;

            int userId = HttpContext.Session.GetInt32("UserId")!.Value;
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            if (user.PasswordHash != Hash(oldPassword)) { ViewBag.Error = "Old password is incorrect."; return View(); }
            if (newPassword != confirmPassword) { ViewBag.Error = "Passwords do not match."; return View(); }
            if (newPassword.Length < 6) { ViewBag.Error = "Password must be at least 6 characters."; return View(); }

            user.PasswordHash = Hash(newPassword);
            user.PasswordResetAt = DateTime.Now;
            user.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("ChangePassword", "SystemAdmin changed own password.");
            TempData["Success"] = "Password changed successfully.";
            return RedirectToAction(nameof(Dashboard));
        }
        private async Task Log(string action, string description)
        {
            _context.ActivityLogs.Add(new ActivityLog
            {
                UserId = HttpContext.Session.GetInt32("UserId"),
                Username = HttpContext.Session.GetString("Username"),
                Role = "SystemAdmin",
                ShopId = null,
                Action = action,
                Description = description,
                Controller = "SystemAdmin",
                ActionName = action,
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }
        private static string Hash(string raw)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(raw)));
        }
    }
}