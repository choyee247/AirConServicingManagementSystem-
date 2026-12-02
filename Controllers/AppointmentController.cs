using AirConServicingManagementSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace AirConServicingManagementSystem.Controllers
{
    public class AppointmentController : Controller
    {
        private readonly DBContext _context;

        public AppointmentController(DBContext context) => _context = context;

        // ============ AUTH ============
        private bool IsShopAdmin() =>
            HttpContext.Session.GetInt32("ShopAdminId") != null &&
            HttpContext.Session.GetString("UserRole") == "ShopAdmin";

        private bool IsGroupTech() =>
            HttpContext.Session.GetInt32("TechnicianGroupId") != null &&
            HttpContext.Session.GetString("UserRole") == "TechnicianGroupAccount";

        private bool IsAnyAuth() => IsShopAdmin() || IsGroupTech();

        private IActionResult? Guard() =>
            IsAnyAuth() ? null : RedirectToAction("Login", "Login");

        private int CurrentShopId => HttpContext.Session.GetInt32("ShopId") ?? 0;
        private int GroupId => HttpContext.Session.GetInt32("TechnicianGroupId") ?? 0;
        private int CurrentUserId => HttpContext.Session.GetInt32("UserId") ?? 0;

        private async Task<List<Technician>> GetMembersAsync()
        {
            var q = _context.Technicians
                .Where(t => t.ShopId == CurrentShopId && !t.IsDeleted);
            if (IsGroupTech()) q = q.Where(t => t.GroupId == GroupId);
            return await q.OrderBy(t => t.Name).ToListAsync();
        }

        // ============ INDEX ============
        public async Task<IActionResult> Index()
        {
            if (Guard() is { } r) return r;

            var today = DateTime.Today;
            var from = today.AddDays(-30);
            var to = today.AddDays(2);

            var q = _context.Appointments
                .Include(a => a.Customer)
                .Include(a => a.Technician)
                .Include(a => a.Group)
                .Include(a => a.CreatedByUser)
                .Include(a => a.ServiceRequests)
                    .ThenInclude(s => s.ServiceRecords)
                .Where(a => a.ShopId == CurrentShopId
                    && a.ScheduledDate >= from
                    && a.ScheduledDate < to);

            if (IsGroupTech())
            {
                q = q.Where(a => a.GroupId == GroupId ||
                    (a.TechnicianId != null &&
                     _context.Technicians.Any(t => t.TechnicianId == a.TechnicianId && t.GroupId == GroupId)));
            }

            var appointments = await q.OrderBy(a => a.ScheduledDate).ToListAsync();

            var serviceIds = appointments
                .SelectMany(a => a.ServiceRequests ?? new List<ServiceRequest>())
                .Select(s => s.ServiceId)
                .Distinct()
                .ToList();

            var paymentMap = new Dictionary<int, int>();

            if (serviceIds.Any())
            {
                var payments = await (
                    from p in _context.Payments
                    join sr in _context.ServiceRecords on p.ServiceRecordId equals sr.Id
                    where p.IsDeleted == false
                        && sr.IsDeleted != true
                        && sr.ServiceRequestId != null
                        && serviceIds.Contains(sr.ServiceRequestId.Value)
                    select new
                    {
                        p.PaymentId,
                        ServiceId = sr.ServiceRequestId.Value
                    }
                ).ToListAsync();

                paymentMap = payments
                    .GroupBy(x => x.ServiceId)
                    .ToDictionary(g => g.Key, g => g.First().PaymentId);
            }

            ViewBag.PaymentMap = paymentMap;
            ViewBag.IsShopAdmin = IsShopAdmin();
            ViewBag.Members = await GetMembersAsync();

            return View(appointments);
        }

        // ============ CREATE (GET) ============
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            if (Guard() is { } r) return r;
            await LoadCreateViewBag();
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Appointment model)
        {
            if (Guard() is { } r) return r;

            model.CreatedByUserId = CurrentUserId;
            model.ShopId = CurrentShopId;
            model.Status = "Pending";

            if (model.ScheduledDate == default)
                model.ScheduledDate = DateTime.Now;

            if (IsGroupTech())
                model.GroupId = GroupId;

            if (IsShopAdmin() && model.GroupId != null)
            {
                bool ok = await _context.TechnicianGroups
                    .AnyAsync(g => g.GroupId == model.GroupId &&
                                   g.ShopId == CurrentShopId && !g.IsDeleted);
                if (!ok)
                {
                    ViewBag.Error = "Invalid group.";
                    await LoadCreateViewBag();
                    return View(model);
                }
            }

            model.TechnicianId = null;

            if (ModelState.IsValid)
            {
                await LoadCreateViewBag();
                return View(model);
            }

            _context.Appointments.Add(model);
            await _context.SaveChangesAsync();
            await Log("CreateAppointment", $"Created #{model.AppointmentId}.");
            TempData["SuccessMessage"] = "Appointment created.";
            return IsShopAdmin()
                ? RedirectToAction("Appointments", "ShopAdmin")
                : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AcceptJob(int appointmentId, int[]? technicianIds)
        {
            var groupId = HttpContext.Session.GetInt32("TechnicianGroupId");
            var role = HttpContext.Session.GetString("UserRole");

            if (groupId == null || role != "TechnicianGroupAccount")
                return RedirectToAction("Login", "Login");

            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.ShopId == CurrentShopId);

            if (appt == null) return NotFound();

            if (appt.GroupId != null && appt.GroupId != groupId.Value)
            {
                TempData["ErrorMessage"] = "This job is not assigned to your group.";
                return RedirectToAction(nameof(Index));
            }

            if (appt.GroupId == null)
                appt.GroupId = groupId.Value;

            var selected = (technicianIds ?? Array.Empty<int>())
                .Where(id => id > 0).Distinct().ToList();

            if (selected.Count > 0)
            {
                var validIds = await _context.Technicians
                    .Where(t => selected.Contains(t.TechnicianId) && t.GroupId == groupId.Value && !t.IsDeleted)
                    .Select(t => t.TechnicianId).ToListAsync();

                if (validIds.Count != selected.Count)
                {
                    TempData["ErrorMessage"] = "Invalid technician.";
                    return RedirectToAction(nameof(Index));
                }
            }

            var primaryTechId = selected.FirstOrDefault();

            if (primaryTechId == 0)
            {
                var members = await GetMembersAsync();
                if (members.Count == 1)
                    primaryTechId = members[0].TechnicianId;
            }

            appt.Status = "Assigned";
            appt.TechnicianId = primaryTechId > 0 ? primaryTechId : appt.TechnicianId;

            var serviceRequest = await _context.ServiceRequests
                .FirstOrDefaultAsync(x => x.AppointmentId == appointmentId);

            if (serviceRequest == null)
            {
                serviceRequest = new ServiceRequest
                {
                    AppointmentId = appointmentId,
                    CustomerId = appt.CustomerId,
                    TechnicianId = primaryTechId > 0 ? primaryTechId : null,
                    Location = appt.Location,
                    Notes = appt.Notes,
                    ServiceType = "Normal",
                    Status = "Assigned",
                    PaymentStatus = "Unpaid",
                    RequestedAt = DateTime.Now
                };
                _context.ServiceRequests.Add(serviceRequest);
            }
            else
            {
                serviceRequest.CustomerId = appt.CustomerId;
                serviceRequest.TechnicianId = primaryTechId > 0 ? primaryTechId : serviceRequest.TechnicianId;
                serviceRequest.Location = appt.Location;
                serviceRequest.Notes = appt.Notes;
                serviceRequest.Status = "Assigned";
                if (string.IsNullOrWhiteSpace(serviceRequest.ServiceType))
                    serviceRequest.ServiceType = "Normal";
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Create", "ServiceRequest", new { appointmentId = appointmentId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeclineJob(int appointmentId)
        {
            var groupId = HttpContext.Session.GetInt32("TechnicianGroupId");
            var role = HttpContext.Session.GetString("UserRole");

            if (groupId == null || role != "TechnicianGroupAccount")
                return RedirectToAction("Login", "Login");

            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.ShopId == CurrentShopId);

            if (appt == null) return NotFound();

            if (appt.GroupId != null && appt.GroupId != groupId.Value)
            {
                TempData["ErrorMessage"] = "This job is not assigned to your group.";
                return RedirectToAction(nameof(Index));
            }

            appt.Status = "Pending";
            appt.TechnicianId = null;
            appt.GroupId = null;

            var serviceRequest = await _context.ServiceRequests
                .FirstOrDefaultAsync(x => x.AppointmentId == appointmentId);

            if (serviceRequest != null)
            {
                serviceRequest.Status = "Cancelled";
                serviceRequest.TechnicianId = null;
            }

            await _context.SaveChangesAsync();

            TempData["Success"] = "Job declined.";
            return RedirectToAction(nameof(Index));
        }
        private async Task LoadCreateViewBag()
        {
            ViewBag.Members = await GetMembersAsync();
            ViewBag.IsShopAdmin = IsShopAdmin();
            ViewBag.Groups = await _context.TechnicianGroups
                .Where(g => g.ShopId == CurrentShopId && !g.IsDeleted)
                .OrderBy(g => g.GroupName).ToListAsync();
            ViewBag.States = await _context.TbStateDivisions
                .OrderBy(x => x.StateDivisionEn).ToListAsync();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignGroup(int appointmentId, int? groupId)
        {
            if (!IsShopAdmin()) return Forbid();

            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.ShopId == CurrentShopId);
            if (appt == null) return NotFound();

            if (groupId != null)
            {
                bool ok = await _context.TechnicianGroups
                    .AnyAsync(g => g.GroupId == groupId && g.ShopId == CurrentShopId && !g.IsDeleted);
                if (!ok)
                {
                    TempData["Error"] = "Invalid group.";
                    return RedirectToAction("Appointments", "ShopAdmin");
                }
            }

            appt.GroupId = groupId;

            if (groupId == null)
            {
                appt.TechnicianId = null;
                appt.Status = "Pending";
            }
            else
            {
                bool techInNewGroup = appt.TechnicianId != null &&
                    await _context.Technicians.AnyAsync(t =>
                        t.TechnicianId == appt.TechnicianId && t.GroupId == groupId);
                if (!techInNewGroup) appt.TechnicianId = null;

                if (appt.TechnicianId == null)
                    appt.Status = "Assigned";
                else
                    appt.Status = "In Progress";
            }

            await _context.SaveChangesAsync();
            await Log("AssignGroup", $"Appointment #{appointmentId} → Group {groupId}.");
            TempData["SuccessMessage"] = "Appointment assigned to group.";

            return RedirectToAction("Appointments", "ShopAdmin");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignMember(int appointmentId, int? technicianId)
        {
            if (!IsGroupTech()) return Forbid();

            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.ShopId == CurrentShopId);
            if (appt == null) return NotFound();

            if (appt.GroupId != GroupId)
            {
                TempData["Error"] = "This appointment is not assigned to your group.";
                return RedirectToAction(nameof(Index));
            }

            if (technicianId != null)
            {
                bool ok = await _context.Technicians
                    .AnyAsync(t => t.TechnicianId == technicianId &&
                                   t.GroupId == GroupId && !t.IsDeleted);
                if (!ok)
                {
                    TempData["Error"] = "Invalid technician.";
                    return RedirectToAction(nameof(Index));
                }
            }

            appt.TechnicianId = technicianId;
            if (technicianId != null && appt.Status == "Assigned")
                appt.Status = "In Progress";

            await _context.SaveChangesAsync();
            await Log("AssignMember", $"Appointment #{appointmentId} → Tech {technicianId}.");
            TempData["SuccessMessage"] = "Technician assigned to appointment.";
            return RedirectToAction(nameof(Index));
        }

        // ============ QUICK CREATE CUSTOMER (AJAX Popup) ============
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> QuickCreateCustomer(
            string name, string phone, string? address, int? stateId, int? townshipId)
        {
            if (!IsAnyAuth()) return Json(new { success = false, message = "Unauthorized." });

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone))
                return Json(new { success = false, message = "Name and Phone are required." });

            // Duplicate check (same shop, same phone)
            bool exists = await _context.Customers.AnyAsync(c =>
                c.ShopId == CurrentShopId && c.Phone == phone && c.IsDeleted != true);
            if (exists)
                return Json(new { success = false, message = "Phone number already exists." });

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var customer = new Customer
                {
                    Name = name.Trim(),
                    Phone = phone.Trim(),
                    Address = address?.Trim(),
                    ShopId = CurrentShopId,
                    CreatedAt = DateTime.Now
                };
                _context.Customers.Add(customer);
                await _context.SaveChangesAsync();

                if (stateId.HasValue && townshipId.HasValue)
                {
                    _context.CustomerLocations.Add(new CustomerLocation
                    {
                        CustomerId = customer.Id,
                        StateDivisionPkid = stateId,
                        TownshipPkid = townshipId,
                        CreatedAt = DateTime.Now
                    });
                    await _context.SaveChangesAsync();
                }

                await tx.CommitAsync();
                await Log("QuickCreateCustomer", $"Created customer '{customer.Name}'.");

                return Json(new
                {
                    success = true,
                    id = customer.Id,
                    text = customer.Name + " (" + customer.Phone + ")",
                    phone = customer.Phone,
                    location = customer.Address ?? ""
                });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ============ GET TOWNSHIPS BY STATE ============
        [HttpGet]
        public async Task<IActionResult> GetTownships(int stateId)
        {
            if (!IsAnyAuth()) return Json(new List<object>());

            var data = await _context.TbTownships
                .Where(x => x.StateDivisionPkid == stateId)
                .OrderBy(x => x.TownshipEn)
                .Select(x => new { id = x.TownshipPkid, text = x.TownshipEn })
                .ToListAsync();
            return Json(data);
        }

        // ============ ASSIGN — SHOPADMIN ONLY ============
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Assign(int appointmentId, int? technicianId)
        {
            if (!IsShopAdmin()) return Forbid();

            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.ShopId == CurrentShopId);
            if (appt == null) return NotFound();

            if (technicianId != null)
            {
                bool ok = await _context.Technicians
                    .AnyAsync(t => t.TechnicianId == technicianId &&
                                   t.ShopId == CurrentShopId && !t.IsDeleted);
                if (!ok)
                {
                    TempData["Error"] = "Invalid technician.";
                    return RedirectToAction("Appointments", "ShopAdmin");
                }
            }

            appt.TechnicianId = technicianId;
            if (technicianId != null && appt.Status == "Pending")
                appt.Status = "Assigned";

            await _context.SaveChangesAsync();
            await Log("AssignAppointment", $"Assigned #{appointmentId}.");
            TempData["SuccessMessage"] = "Technician assigned.";
            return RedirectToAction("Appointments", "ShopAdmin");
        }

        // ============ DETAILS ============
        public async Task<IActionResult> Details(int id)
        {
            if (Guard() is { } r) return r;

            var appt = await _context.Appointments
                .Include(a => a.Customer)
                .Include(a => a.Technician).ThenInclude(t => t!.Group)
                .Include(a => a.CreatedByUser)
                .FirstOrDefaultAsync(a => a.AppointmentId == id && a.ShopId == CurrentShopId);
            if (appt == null) return NotFound();
            if (IsGroupTech() && !await CanAccess(appt)) return Forbid();

            ViewBag.IsShopAdmin = IsShopAdmin();
            return View(appt);
        }

        // ============ CANCEL ============
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            if (Guard() is { } r) return r;

            var appt = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == id && a.ShopId == CurrentShopId);
            if (appt == null) return NotFound();
            if (IsGroupTech() && !await CanAccess(appt)) return Forbid();

            appt.Status = "Cancelled";
            await _context.SaveChangesAsync();
            await Log("CancelAppointment", $"Cancelled #{id}.");
            TempData["SuccessMessage"] = "Appointment cancelled.";
            return IsShopAdmin()
                ? RedirectToAction("Appointments", "ShopAdmin")
                : RedirectToAction(nameof(Index));
        }

        // ============ SEARCH CUSTOMERS (Select2) ============
        [HttpGet]
        public async Task<IActionResult> SearchCustomers(string? search)
        {
            if (!IsAnyAuth()) return Json(new List<object>());

            var q = _context.Customers
                .Where(c => c.IsDeleted != true && c.ShopId == CurrentShopId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                q = q.Where(c => c.Name.Contains(search) || c.Phone.Contains(search));
            }

            var list = await q.OrderBy(c => c.Name).Take(20)
                .Select(c => new { id = c.Id, text = c.Name + " (" + c.Phone + ")" })
                .ToListAsync();
            return Json(list);
        }

        // ============ GET CUSTOMER INFO ============
        [HttpGet]
        public async Task<IActionResult> GetCustomerInfo(int id)
        {
            if (!IsAnyAuth()) return Json(null);

            var c = await _context.Customers
                .Include(x => x.CustomerLocations).ThenInclude(x => x.StateDivisionPk)
                .Include(x => x.CustomerLocations).ThenInclude(x => x.TownshipPk)
                .FirstOrDefaultAsync(x => x.Id == id && x.ShopId == CurrentShopId);
            if (c == null) return Json(null);

            var loc = c.CustomerLocations.FirstOrDefault();
            string location = c.Address ?? "";
            if (loc != null)
            {
                var state = loc.StateDivisionPk?.StateDivisionEn ?? "";
                var township = loc.TownshipPk?.TownshipEn ?? "";
                location = $"{c.Address}, {state}, {township}";
            }
            return Json(new { name = c.Name, phone = c.Phone, location });
        }

        // ============ HELPERS ============
        private async Task<bool> CanAccess(Appointment appt)
        {
            if (appt.TechnicianId == null) return true;
            var ids = await _context.Technicians
                .Where(t => t.GroupId == GroupId && !t.IsDeleted)
                .Select(t => t.TechnicianId).ToListAsync();
            return ids.Contains(appt.TechnicianId.Value);
        }

        private async Task Log(string action, string description)
        {
            _context.ActivityLogs.Add(new ActivityLog
            {
                UserId = CurrentUserId,
                Username = HttpContext.Session.GetString("Username"),
                Role = HttpContext.Session.GetString("UserRole"),
                ShopId = CurrentShopId,
                Action = action,
                Description = description,
                Controller = "Appointment",
                ActionName = action,
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }
    }
}