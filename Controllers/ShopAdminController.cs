using AirConServicingManagementSystem.Models;
using AirConServicingManagementSystem.ViewsModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace AirConServicingManagementSystem.Controllers
{
    public class ShopAdminController : Controller
    {
        private readonly DBContext _context;

        public ShopAdminController(DBContext context) => _context = context;

        private bool IsAuth() =>
            HttpContext.Session.GetInt32("ShopAdminId") != null &&
            HttpContext.Session.GetString("UserRole") == "ShopAdmin";

        private IActionResult? Guard() =>
            IsAuth() ? null : RedirectToAction("Login", "Login");

        private int ShopId => HttpContext.Session.GetInt32("ShopId") ?? 0;
        private int UserId => HttpContext.Session.GetInt32("UserId") ?? 0;
        public async Task<IActionResult> Dashboard()
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var vm = new ShopAdminDashboardViewModel
            {
                ShopName = HttpContext.Session.GetString("ShopName") ?? "",
                AdminName = HttpContext.Session.GetString("Username") ?? "",
                CurrentDateTime = DateTime.Now,
                TotalTechnicians = await _context.Technicians.CountAsync(t => t.ShopId == shopId && !t.IsDeleted),
                AvailableTechnicians = await _context.Technicians.CountAsync(t => t.ShopId == shopId && !t.IsDeleted && t.IsAvailable),
                TotalCustomers = await _context.Customers.CountAsync(c => c.ShopId == shopId),
                TotalGroups = await _context.TechnicianGroups.CountAsync(g => g.ShopId == shopId && !g.IsDeleted),
                TotalAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId),
                TodayAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId &&
                    a.ScheduledDate >= DateTime.Today && a.ScheduledDate < DateTime.Today.AddDays(1)),
                PendingAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId && a.Status == "Pending"),
                CompletedAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId && a.Status == "Completed"),
                TotalServiceRecords = await _context.ServiceRecords.CountAsync(s => s.ShopId == shopId),
                NewComplaints = await _context.Complaints.CountAsync(c => c.Technician!.ShopId == shopId && c.Status == "New"),
                InProgressComplaints = await _context.Complaints.CountAsync(c => c.Technician!.ShopId == shopId && c.Status == "In Progress"),
                ResolvedComplaints = await _context.Complaints.CountAsync(c => c.Technician!.ShopId == shopId && c.Status == "Resolved"),
            };

            vm.BusyTechnicians = vm.TotalTechnicians - vm.AvailableTechnicians;
            vm.OnLeaveTechnicians = await _context.Technicians
                .CountAsync(t => t.ShopId == shopId && !t.IsDeleted && t.LeaveDate != null);

            vm.Technicians = await _context.Technicians.Include(t => t.Group)
                .Where(t => t.ShopId == shopId && !t.IsDeleted)
                .OrderByDescending(t => t.IsAvailable).Take(5).ToListAsync();

            var fb = await _context.CustomerFeedbacks.Include(f => f.Customer)
                .Where(f => f.Technician!.ShopId == shopId)
                .OrderByDescending(f => f.CreatedAt).Take(3).ToListAsync();
            vm.RecentFeedbacks = fb;
            vm.AverageRating = fb.Any() ? fb.Average(f => f.Rating) : 0;

            vm.RecentComplaints = await _context.Complaints.Include(c => c.Customer)
                .Where(c => c.Technician!.ShopId == shopId)
                .OrderByDescending(c => c.CreatedAt).Take(3).ToListAsync();

            vm.RecentAppointments = await _context.Appointments
                .Include(a => a.Customer).Include(a => a.Technician)
                .Where(a => a.ShopId == shopId)
                .OrderByDescending(a => a.ScheduledDate).Take(5).ToListAsync();

            return View(vm);
        }
        public async Task<IActionResult> Groups()
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var groups = await _context.TechnicianGroups
                .Include(g => g.Technicians).Include(g => g.Users)
                .Where(g => g.ShopId == shopId && !g.IsDeleted)
                .OrderBy(g => g.GroupName).ToListAsync();

            var shop = await _context.Shops.FindAsync(shopId);
            ViewBag.MaxGroupAccounts = shop?.MaxGroupAccounts ?? 3;
            ViewBag.MaxMembersPerGroup = shop?.MaxMembersPerGroup ?? 5;
            ViewBag.CurrentAccounts = groups.Count(g =>
                g.Users.Any(u => u.Role == "TechnicianGroupAccount" && u.IsDeleted != true));

            return View(groups);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGroup(string groupName, string? description,
            string accountUsername, string accountPassword, string? confirmPassword)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            if (string.IsNullOrWhiteSpace(groupName) || string.IsNullOrWhiteSpace(accountUsername) ||
                string.IsNullOrWhiteSpace(accountPassword))
            { TempData["Error"] = "Group name, Username, Password required."; return RedirectToAction(nameof(Groups)); }

            if (accountPassword != confirmPassword)
            { TempData["Error"] = "Passwords do not match."; return RedirectToAction(nameof(Groups)); }

            if (accountPassword.Length < 6)
            { TempData["Error"] = "Password must be at least 6 characters."; return RedirectToAction(nameof(Groups)); }

            var shop = await _context.Shops.FindAsync(shopId);
            if (shop == null) return NotFound();

            int curAcc = await _context.Users
                .CountAsync(u => u.ShopId == shopId && u.Role == "TechnicianGroupAccount" && u.IsDeleted != true);
            if (curAcc >= shop.MaxGroupAccounts)
            { TempData["Error"] = $"Account limit reached ({shop.MaxGroupAccounts})."; return RedirectToAction(nameof(Groups)); }

            if (await _context.TechnicianGroups.AnyAsync(g =>
                g.ShopId == shopId && g.GroupName == groupName && !g.IsDeleted))
            { TempData["Error"] = "Group name already exists."; return RedirectToAction(nameof(Groups)); }

            if (await _context.Users.AnyAsync(u => u.Username == accountUsername))
            { TempData["Error"] = "Username already exists."; return RedirectToAction(nameof(Groups)); }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var group = new TechnicianGroup
                {
                    ShopId = shopId,
                    GroupName = groupName.Trim(),
                    Description = description?.Trim(),
                    IsActive = true,
                    IsDeleted = false,
                    CreatedAt = DateTime.Now
                };
                _context.TechnicianGroups.Add(group);
                await _context.SaveChangesAsync();

                _context.Users.Add(new User
                {
                    Username = accountUsername.Trim(),
                    PasswordHash = Hash(accountPassword),
                    Role = "TechnicianGroupAccount",
                    ShopId = shopId,
                    GroupId = group.GroupId,
                    IsActive = true,
                    IsDeleted = false,
                    CreatedAt = DateTime.Now
                });
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await Log("CreateGroup", $"Created group '{group.GroupName}' + account '{accountUsername}'.");
                TempData["Success"] = "Group + account created.";
                return RedirectToAction(nameof(Groups));
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                TempData["Error"] = "Error: " + ex.Message;
                return RedirectToAction(nameof(Groups));
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteGroup(int id)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var group = await _context.TechnicianGroups
                .FirstOrDefaultAsync(g => g.GroupId == id && g.ShopId == shopId && !g.IsDeleted);
            if (group == null) return NotFound();

            if (await _context.Technicians.AnyAsync(t => t.GroupId == id && !t.IsDeleted))
            { TempData["Error"] = "Remove members first."; return RedirectToAction(nameof(Groups)); }

            group.IsDeleted = true;
            group.IsActive = false;

            var acc = await _context.Users
                .FirstOrDefaultAsync(u => u.GroupId == id && u.Role == "TechnicianGroupAccount");
            if (acc != null) { acc.IsActive = false; acc.IsDeleted = true; acc.DeletedAt = DateTime.Now; }

            await _context.SaveChangesAsync();
            await Log("DeleteGroup", $"Deleted group '{group.GroupName}' + account.");
            TempData["Success"] = "Group deleted.";
            return RedirectToAction(nameof(Groups));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetGroupPassword(int userId, string newPassword)
        {
            if (Guard() is { } r) return r;
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            { TempData["Error"] = "Password must be at least 6 characters."; return RedirectToAction(nameof(Groups)); }

            var user = await _context.Users.FirstOrDefaultAsync(u =>
                u.Id == userId && u.ShopId == ShopId && u.Role == "TechnicianGroupAccount");
            if (user == null) { TempData["Error"] = "Account not found."; return RedirectToAction(nameof(Groups)); }

            user.PasswordHash = Hash(newPassword);
            user.PasswordResetAt = DateTime.Now;
            user.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("ResetGroupPassword", $"Reset password for '{user.Username}'.");
            TempData["Success"] = $"Password reset for '{user.Username}'.";
            return RedirectToAction(nameof(Groups));
        }
        public async Task<IActionResult> Technicians(string? search, int? groupId)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var q = _context.Technicians.Include(t => t.Group)
                .Where(t => t.ShopId == shopId && !t.IsDeleted);
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(t => t.Name.Contains(search) || t.PhoneNumber.Contains(search));
            if (groupId != null) q = q.Where(t => t.GroupId == groupId);

            await LoadGroupsViewBag();
            ViewBag.Search = search;
            ViewBag.GroupId = groupId;
            return View(await q.OrderBy(t => t.Group!.GroupName).ThenBy(t => t.Name).ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> CreateTechnician()
        {
            if (Guard() is { } r) return r;
            await LoadGroupsViewBag();
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTechnician(
            string name, string phoneNumber, string? email, string? address, int groupId)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phoneNumber) || groupId == 0)
            {
                ViewBag.Error = "Name, Phone, Group required.";
                await LoadGroupsViewBag();
                return View();
            }

            var group = await _context.TechnicianGroups
                .FirstOrDefaultAsync(g => g.GroupId == groupId && g.ShopId == shopId && !g.IsDeleted);
            if (group == null)
            { ViewBag.Error = "Invalid group."; await LoadGroupsViewBag(); return View(); }

            var shop = await _context.Shops.FindAsync(shopId);
            int count = await _context.Technicians.CountAsync(t => t.GroupId == groupId && !t.IsDeleted);
            if (shop != null && count >= shop.MaxMembersPerGroup)
            {
                ViewBag.Error = $"Group '{group.GroupName}' is full ({shop.MaxMembersPerGroup} max).";
                await LoadGroupsViewBag();
                return View();
            }

            _context.Technicians.Add(new Technician
            {
                ShopId = shopId,
                GroupId = groupId,
                Name = name.Trim(),
                PhoneNumber = phoneNumber.Trim(),
                Email = string.IsNullOrWhiteSpace(email) ? "" : email.Trim(),
                Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
                TechnicianRole = "General",
                IsAvailable = true,
                IsDeleted = false,
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();

            await Log("CreateTechnician", $"Added member '{name}' to '{group.GroupName}'.");
            TempData["Success"] = $"Member '{name}' added to '{group.GroupName}'.";
            return RedirectToAction(nameof(Technicians));
        }

        [HttpGet]
        public async Task<IActionResult> EditTechnician(int id)
        {
            if (Guard() is { } r) return r;
            var tech = await _context.Technicians
                .FirstOrDefaultAsync(t => t.TechnicianId == id && t.ShopId == ShopId && !t.IsDeleted);
            if (tech == null) return NotFound();
            await LoadGroupsViewBag();
            return View(tech);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditTechnician(int id, string name, string phoneNumber,
            string? email, string? address, int? groupId, bool isAvailable)
        {
            if (Guard() is { } r) return r;
            var tech = await _context.Technicians
                .FirstOrDefaultAsync(t => t.TechnicianId == id && t.ShopId == ShopId && !t.IsDeleted);
            if (tech == null) return NotFound();

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phoneNumber) || groupId == null)
            {
                ViewBag.Error = "Name, Phone, Group required.";
                await LoadGroupsViewBag();
                return View(tech);
            }

            var group = await _context.TechnicianGroups
                .FirstOrDefaultAsync(g => g.GroupId == groupId && g.ShopId == ShopId && !g.IsDeleted);
            if (group == null)
            {
                ViewBag.Error = "Invalid group.";
                await LoadGroupsViewBag();
                return View(tech);
            }

            var shop = await _context.Shops.FindAsync(ShopId);
            if (tech.GroupId != groupId && shop != null)
            {
                int count = await _context.Technicians
                    .CountAsync(t => t.GroupId == groupId && !t.IsDeleted);
                if (count >= shop.MaxMembersPerGroup)
                {
                    ViewBag.Error = $"Group '{group.GroupName}' is full ({shop.MaxMembersPerGroup} max).";
                    await LoadGroupsViewBag();
                    return View(tech);
                }
            }

            tech.Name = name.Trim();
            tech.PhoneNumber = phoneNumber.Trim();
            tech.Email = string.IsNullOrWhiteSpace(email) ? (tech.Email ?? "") : email.Trim();
            tech.Address = address?.Trim();
            tech.GroupId = groupId;
            tech.IsAvailable = isAvailable;
            tech.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("EditTechnician", $"Edited member '{tech.Name}'.");
            TempData["Success"] = "Member updated.";
            return RedirectToAction(nameof(Technicians));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteTechnician(int id)
        {
            if (Guard() is { } r) return r;
            var tech = await _context.Technicians
                .FirstOrDefaultAsync(t => t.TechnicianId == id && t.ShopId == ShopId && !t.IsDeleted);
            if (tech == null) return NotFound();

            tech.IsDeleted = true;
            tech.DeletedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("DeleteTechnician", $"Deleted member '{tech.Name}'.");
            TempData["Success"] = $"Member '{tech.Name}' deleted.";
            return RedirectToAction(nameof(Technicians));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleAvailability(int id)
        {
            if (Guard() is { } r) return r;
            var tech = await _context.Technicians
                .FirstOrDefaultAsync(t => t.TechnicianId == id && t.ShopId == ShopId && !t.IsDeleted);
            if (tech == null) return NotFound();

            tech.IsAvailable = !tech.IsAvailable;
            tech.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            TempData["Success"] = $"'{tech.Name}' is now {(tech.IsAvailable ? "Available" : "Unavailable")}.";
            return RedirectToAction(nameof(Technicians));
        }

        private async Task LoadGroupsViewBag()
        {
            ViewBag.Groups = await _context.TechnicianGroups
                .Where(g => g.ShopId == ShopId && !g.IsDeleted)
                .OrderBy(g => g.GroupName).ToListAsync();

            ViewBag.MemberCounts = await _context.Technicians
                .Where(t => t.ShopId == ShopId && !t.IsDeleted && t.GroupId != null)
                .GroupBy(t => t.GroupId!.Value)
                .Select(g => new { GroupId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.GroupId, x => x.Count);

            ViewBag.MaxMembers = (await _context.Shops.FindAsync(ShopId))?.MaxMembersPerGroup ?? 5;
        }
        public async Task<IActionResult> Customers(string? search)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var q = _context.Customers.Where(c => c.ShopId == shopId);
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(c => c.Name.Contains(search) || (c.Phone != null && c.Phone.Contains(search)));

            ViewBag.Search = search;
            return View(await q.OrderByDescending(c => c.CreatedAt).ToListAsync());
        }
        public async Task<IActionResult> Appointments(string? status, DateTime? date)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var q = _context.Appointments
                .Include(a => a.Customer)
                .Include(a => a.Technician)
                .Include(a => a.Group)            
                .Include(a => a.CreatedByUser)
                .Where(a => a.ShopId == shopId);

            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(a => a.Status == status);
            if (date != null) q = q.Where(a => a.ScheduledDate >= date && a.ScheduledDate < date.Value.AddDays(1));

            ViewBag.Technicians = await _context.Technicians
                .Where(t => t.ShopId == shopId && !t.IsDeleted && t.IsAvailable).ToListAsync();
            ViewBag.Groups = await _context.TechnicianGroups
                .Where(g => g.ShopId == shopId && !g.IsDeleted)
                .OrderBy(g => g.GroupName).ToListAsync();
            ViewBag.Status = status;
            ViewBag.Date = date;
            return View(await q.OrderByDescending(a => a.ScheduledDate).ToListAsync());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignTechnician(int appointmentId, int? technicianId)
        {
            if (Guard() is { } r) return r;
            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.ShopId == ShopId);
            if (appt == null) return NotFound();

            if (technicianId != null)
            {
                bool ok = await _context.Technicians
                    .AnyAsync(t => t.TechnicianId == technicianId && t.ShopId == ShopId && !t.IsDeleted);
                if (!ok) { TempData["Error"] = "Invalid technician."; return RedirectToAction(nameof(Appointments)); }
            }

            appt.TechnicianId = technicianId;
            if (technicianId != null && appt.Status == "Pending") appt.Status = "Assigned";
            await _context.SaveChangesAsync();

            await Log("AssignTechnician", $"Appointment #{appointmentId} assigned.");
            TempData["Success"] = "Technician assigned.";
            return RedirectToAction(nameof(Appointments));
        }
        public async Task<IActionResult> ServiceRecords(string? search, DateTime? from, DateTime? to)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var q = _context.ServiceRecords.Include(s => s.Customer).Include(s => s.Technician)
                .Where(s => s.ShopId == shopId);
            if (from != null) q = q.Where(s => s.ServiceDate >= from);
            if (to != null) q = q.Where(s => s.ServiceDate <= to.Value.AddDays(1));

            ViewBag.Search = search;
            ViewBag.From = from;
            ViewBag.To = to;
            return View(await q.OrderByDescending(s => s.ServiceDate).ToListAsync());
        }
        public async Task<IActionResult> Feedback()
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;
            var feedbacks = await _context.CustomerFeedbacks
                .Include(f => f.Customer).Include(f => f.Technician)
                .Where(f => f.Technician!.ShopId == shopId)
                .OrderByDescending(f => f.CreatedAt).ToListAsync();
            return View(feedbacks);
        }
        public async Task<IActionResult> Complaints(string? status)
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;

            var q = _context.Complaints.Include(c => c.Customer).Include(c => c.Technician)
                .Where(c => c.Technician!.ShopId == shopId);
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(c => c.Status == status);

            ViewBag.Status = status;
            return View(await q.OrderByDescending(c => c.CreatedAt).ToListAsync());
        }
        public async Task<IActionResult> Calendar()
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;
            var appointments = await _context.Appointments
                .Include(a => a.Customer).Include(a => a.Technician)
                .Where(a => a.ShopId == shopId &&
                    a.ScheduledDate >= DateTime.Today.AddMonths(-1) &&
                    a.ScheduledDate <= DateTime.Today.AddMonths(2))
                .ToListAsync();
            return View(appointments);
        }
        public async Task<IActionResult> Availability()
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;
            var techs = await _context.Technicians.Include(t => t.Group)
                .Where(t => t.ShopId == shopId && !t.IsDeleted)
                .OrderByDescending(t => t.IsAvailable).ThenBy(t => t.Name).ToListAsync();
            return View(techs);
        }
        public async Task<IActionResult> Reports()
        {
            if (Guard() is { } r) return r;
            int shopId = ShopId;
            ViewBag.TotalServiceRecords = await _context.ServiceRecords.CountAsync(s => s.ShopId == shopId);
            ViewBag.TotalAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId);
            ViewBag.CompletedAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId && a.Status == "Completed");
            ViewBag.PendingAppointments = await _context.Appointments.CountAsync(a => a.ShopId == shopId && a.Status == "Pending");
            return View();
        }
        public async Task<IActionResult> Profile()
        {
            if (Guard() is { } r) return r;
            var user = await _context.Users.Include(u => u.Shop)
                .FirstOrDefaultAsync(u => u.Id == UserId);
            return user == null ? NotFound() : View(user);
        }

        [HttpGet]
        public IActionResult ChangePassword() => Guard() ?? View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string oldPassword, string newPassword, string confirmPassword)
        {
            if (Guard() is { } r) return r;
            var user = await _context.Users.FindAsync(UserId);
            if (user == null) return NotFound();

            if (user.PasswordHash != Hash(oldPassword)) { ViewBag.Error = "Old password is incorrect."; return View(); }
            if (newPassword != confirmPassword) { ViewBag.Error = "Passwords do not match."; return View(); }
            if (newPassword.Length < 6) { ViewBag.Error = "Password must be at least 6 characters."; return View(); }

            user.PasswordHash = Hash(newPassword);
            user.PasswordResetAt = DateTime.Now;
            user.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            await Log("ChangePassword", "ShopAdmin changed own password.");
            TempData["Success"] = "Password changed successfully.";
            return RedirectToAction(nameof(Dashboard));
        }
        private async Task Log(string action, string description)
        {
            _context.ActivityLogs.Add(new ActivityLog
            {
                UserId = UserId,
                Username = HttpContext.Session.GetString("Username"),
                Role = "ShopAdmin",
                ShopId = ShopId,
                Action = action,
                Description = description,
                Controller = "ShopAdmin",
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