using AirConServicingManagementSystem.Models;
using AirConServicingManagementSystem.Services;
using AirConServicingManagementSystem.ViewModels;
using AirConServicingManagementSystem.ViewsModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirConServicingManagementSystem.Controllers
{
    public class TechnicianServiceController : Controller
    {
        private readonly DBContext _context;
        private readonly QrService _qrService;

        public TechnicianServiceController(DBContext context, QrService qrService)
        {
            _context = context;
            _qrService = qrService;
        }

        private bool IsAuth() =>
            HttpContext.Session.GetInt32("TechnicianGroupId") != null &&
            HttpContext.Session.GetString("UserRole") == "TechnicianGroupAccount";

        private IActionResult? Guard() =>
            IsAuth() ? null : RedirectToAction("Login", "Login");

        private int GroupId => HttpContext.Session.GetInt32("TechnicianGroupId") ?? 0;
        private int ShopId => HttpContext.Session.GetInt32("ShopId") ?? 0;

        public async Task<IActionResult> Dashboard()
        {
            if (Guard() is { } r) return r;
            int groupId = GroupId;
            int shopId = ShopId;

            var group = await _context.TechnicianGroups
                .Include(g => g.Technicians)
                .FirstOrDefaultAsync(g => g.GroupId == groupId && !g.IsDeleted);
            if (group == null) return NotFound();

            var memberIds = group.Technicians
                .Where(t => !t.IsDeleted).Select(t => t.TechnicianId).ToList();

            var vm = new TechnicianDashboardVM
            {
                GroupName = group.GroupName,
                ShopName = HttpContext.Session.GetString("ShopName") ?? "",
                CurrentDateTime = DateTime.Now,
                TotalMembers = memberIds.Count,
                AvailableMembers = group.Technicians.Count(t => !t.IsDeleted && t.IsAvailable),
                Members = group.Technicians.Where(t => !t.IsDeleted).Take(5).ToList(),

                AssignedCount = await _context.ServiceRequests
                    .CountAsync(s => memberIds.Contains(s.TechnicianId ?? 0) && s.Status == "Assigned"),
                PendingCount = await _context.ServiceRequests
                    .CountAsync(s => memberIds.Contains(s.TechnicianId ?? 0) && s.Status == "Pending"),
                InProgressCount = await _context.ServiceRequests
                    .CountAsync(s => memberIds.Contains(s.TechnicianId ?? 0) && s.Status == "In Progress"),
                CompletedCount = await _context.ServiceRequests
                    .CountAsync(s => memberIds.Contains(s.TechnicianId ?? 0) && s.Status == "Completed"),
            };

            var today = DateTime.Today;
            vm.TodayJobs = await _context.TechnicianSchedulePlans
                .Include(x => x.Customer)
                .Where(x => memberIds.Contains(x.TechnicianId) && x.PlannedDate.Date == today)
                .OrderBy(x => x.PlannedDate)
                .Take(5).ToListAsync();
            vm.TodayJobCount = vm.TodayJobs.Count;

            vm.RecentAppointments = await _context.Appointments
                .Include(a => a.Customer).Include(a => a.Technician)
                .Where(a => a.ShopId == shopId && a.Technician != null &&
                            memberIds.Contains(a.TechnicianId ?? 0))
                .OrderByDescending(a => a.ScheduledDate).Take(5).ToListAsync();

            vm.ServiceReminders = await _context.ServiceReminders
                .Include(r => r.Customer).Include(r => r.AirConUnit)
                .Where(r => r.IsDeleted == false && r.SentStatus == false)
                .OrderBy(r => r.ReminderDate).Take(3).ToListAsync();
            vm.ReminderCount = await _context.ServiceReminders
                .CountAsync(r => r.IsDeleted == false && r.SentStatus == false);

            vm.RecentTasks = await _context.ServiceRequests
                .Include(x => x.Customer)
                .Where(x => memberIds.Contains(x.TechnicianId ?? 0))
                .OrderByDescending(x => x.CreatedAt).Take(3).ToListAsync();

            vm.Complaints = await _context.Complaints
                .Include(x => x.Customer)
                .Where(x => memberIds.Contains(x.TechnicianId ?? 0) && !x.IsDeleted)
                .OrderByDescending(x => x.CreatedAt).Take(3).ToListAsync();
            vm.ComplaintCount = await _context.Complaints
                .CountAsync(x => memberIds.Contains(x.TechnicianId ?? 0) && !x.IsDeleted);

            vm.Feedbacks = await _context.CustomerFeedbacks
                .Include(x => x.Customer)
                .Where(x => memberIds.Contains(x.TechnicianId ?? 0) && !x.IsDeleted)
                .OrderByDescending(x => x.CreatedAt).Take(3).ToListAsync();
            vm.FeedbackCount = await _context.CustomerFeedbacks
                .CountAsync(x => memberIds.Contains(x.TechnicianId ?? 0) && !x.IsDeleted);
            vm.AverageRating = vm.FeedbackCount > 0
                ? await _context.CustomerFeedbacks
                    .Where(x => memberIds.Contains(x.TechnicianId ?? 0) && !x.IsDeleted)
                    .AverageAsync(x => (double)x.Rating)
                : 0;

            return View(vm);
        }

        public async Task<IActionResult> TeamMembers()
        {
            if (Guard() is { } r) return r;
            var members = await _context.Technicians
                .Include(t => t.Group)
                .Where(t => t.GroupId == GroupId && !t.IsDeleted)
                .OrderByDescending(t => t.IsAvailable)
                .ThenBy(t => t.Name).ToListAsync();
            return View(members);
        }

        public async Task<IActionResult> Availability()
        {
            if (Guard() is { } r) return r;
            var members = await _context.Technicians
                .Include(t => t.Group)
                .Where(t => t.GroupId == GroupId && !t.IsDeleted)
                .OrderByDescending(t => t.IsAvailable)
                .ThenBy(t => t.Name).ToListAsync();
            return View(members);
        }

        public async Task<IActionResult> Assigned()
        {
            int techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;
            if (techId == 0) return Content("Technician session missing ❌");

            var list = await _context.ServiceRequests
                 .Include(x => x.Customer)
                 .Include(x => x.AirConUnits).ThenInclude(a => a.Brand)
                 .Include(x => x.AirConUnits).ThenInclude(a => a.Model)
                 .Where(x => x.TechnicianId == techId && x.Status == "In Progress")
                 .OrderByDescending(x => x.RequestedAt)
                 .ToListAsync();

            return View(list);
        }

        public async Task<IActionResult> Pending()
        {
            int techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;

            var data = await _context.ServiceRequests
                .Include(s => s.Customer)
                .Include(s => s.AirConUnits)
                .Where(s => s.Status == ServiceStatus.Pending)
                .ToListAsync();

            return View(data);
        }

        public async Task<IActionResult> Accepted()
        {
            int techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;

            var data = await _context.ServiceRequests
                .Include(s => s.Customer)
                .Include(s => s.AirConUnits)
                .Where(s => s.TechnicianId == techId && s.Status == ServiceStatus.Accepted)
                .ToListAsync();

            return View(data);
        }

        public async Task<IActionResult> Completed()
        {
            int techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;

            var data = await _context.ServiceRequests
                .Include(s => s.Customer)
                .Include(s => s.AirConUnits)
                .Where(s => s.TechnicianId == techId && s.Status == ServiceStatus.Completed)
                .ToListAsync();

            return View(data);
        }

        public async Task<IActionResult> Accept(int id)
        {
            int techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;
            if (techId == 0) return RedirectToAction("Login", "Login");

            var service = await _context.ServiceRequests.FindAsync(id);
            if (service == null) return NotFound();
            if (service.Status != ServiceStatus.Pending) return BadRequest("This request is not pending.");

            service.Status = ServiceStatus.Accepted;
            service.TechnicianId = techId;

            await _context.SaveChangesAsync();
            return RedirectToAction("Assigned");
        }

        public async Task<IActionResult> Reject(int id)
        {
            var service = await _context.ServiceRequests.FindAsync(id);
            if (service == null) return NotFound();

            service.Status = ServiceStatus.Rejected;
            service.TechnicianId = null;

            await _context.SaveChangesAsync();
            return RedirectToAction("Dashboard");
        }
        public async Task<IActionResult> Complete(int id)
        {
            var techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;
            var groupId = HttpContext.Session.GetInt32("TechnicianGroupId");

            if (techId == 0 && groupId == null)
                return RedirectToAction("Login", "Login");

            var service = await _context.ServiceRequests
                .Include(x => x.Customer)
                .Include(x => x.Technician)
                .Include(x => x.Appointment)
                .FirstOrDefaultAsync(x => x.ServiceId == id);

            if (service == null) return NotFound();
            if (service.Status == "Completed") return Content("Already Completed");

            var group = groupId != null
                ? await _context.TechnicianGroups.FirstOrDefaultAsync(g => g.GroupId == groupId.Value)
                : null;
            ViewBag.GroupName = group?.GroupName ?? service.Technician?.Name ?? "—";

            var aircons = await _context.AirConUnits
                .Include(x => x.Brand)
                .Include(x => x.Model)
                .Include(x => x.Warranty)
                .Include(x => x.MaintenanceSchedules)
                .Where(x => x.CustomerId == service.CustomerId && x.IsDeleted != true && x.ServiceId == service.ServiceId)
                .ToListAsync();

            if (aircons.Count == 0)
            {
                TempData["Error"] = "No AirCon units found. Please add at least one.";
                return RedirectToAction("Create", "AirConUnit", new { serviceId = service.ServiceId });
            }

            var completedAirConIds = await _context.ServiceRecordUnits
                .Where(x => x.ServiceRecord.ServiceRequestId == service.ServiceId)
                .Select(x => x.AirConUnitId)
                .Distinct()
                .ToListAsync();

            var unitGroups = aircons
                .GroupBy(x => new { x.BrandId, x.ModelId, x.InstallationType })
                .Select(g =>
                {
                    var first = g.First();
                    var groupAirConIds = g.Select(x => x.Id).ToList();
                    int completedQuantity = groupAirConIds.Count(x => completedAirConIds.Contains(x));
                    int remainingQuantity = groupAirConIds.Count - completedQuantity;

                    return new ServiceUnitVM
                    {
                        AirConUnitIds = groupAirConIds,
                        BrandName = first.Brand?.BrandName,
                        ModelName = first.Model?.ModelName,
                        TotalQuantity = groupAirConIds.Count,
                        CompletedQuantity = completedQuantity,
                        InstallationType = first.InstallationType,
                        HasWarranty = first.Warranty != null,
                        WarrantyStartDate = first.Warranty?.StartDate,
                        WarrantyEndDate = first.Warranty?.EndDate,
                        ContractMonths = first.Warranty != null
                            ? (first.Warranty.EndDate - first.Warranty.StartDate).Days / 30
                            : first.WarrantyPeriodMonths,
                        IsFreeService = first.Warranty != null && first.Warranty.EndDate >= DateTime.Now,
                        MaintenanceMonths = first.InstallationType == "New" ? first.NextServiceOption ?? 3 : null,
                        IsSelected = false
                    };
                })
                .Where(x => x.RemainingQuantity > 0)
                .ToList();

            var model = new CompleteServiceViewModel
            {
                ServiceId = service.ServiceId,
                CustomerName = service.Customer?.Name,
                PhoneNumber = service.Customer?.Phone,
                Address = service.Customer?.Address,
                TechnicianName = service.Technician?.Name,
                JobNo = "JOB-" + service.ServiceId,
                Units = unitGroups,
                CompletedDate = DateTime.Now
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Complete(CompleteServiceViewModel model, string submitAction = "details")
        {
            var techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;
            var groupId = HttpContext.Session.GetInt32("TechnicianGroupId");

            if (techId == 0 && groupId == null)
                return RedirectToAction("Login", "Login");

            var service = await _context.ServiceRequests
                .Include(x => x.Customer)
                .FirstOrDefaultAsync(x => x.ServiceId == model.ServiceId);

            if (service == null) return NotFound();
            if (service.Status == "Completed") return Content("Already Completed");

            if (techId == 0)
                techId = service.TechnicianId ?? 0;

            if (techId == 0 && groupId != null)
            {
                var member = await _context.Technicians
                    .Where(t => t.GroupId == groupId && !t.IsDeleted)
                    .OrderBy(t => t.Name)
                    .FirstOrDefaultAsync();
                if (member != null) techId = member.TechnicianId;
            }

            if (techId == 0)
            {
                TempData["Error"] = "No technician assigned to this group.";
                return RedirectToAction("Complete", new { id = service.ServiceId });
            }

            if (model.Units == null || !model.Units.Any())
            {
                TempData["Error"] = "No AC units found.";
                return RedirectToAction("Complete", new { id = service.ServiceId });
            }

            var record = new ServiceRecord
            {
                ServiceRequestId = service.ServiceId,
                CustomerId = service.CustomerId,
                TechnicianId = techId,
                CreatedAt = DateTime.Now,
                IsDeleted = false,
                Status = "Unpaid",
                TechnicianNote = model.TechnicianNote,
                PartsReplaced = model.PartsReplaced
            };

            _context.ServiceRecords.Add(record);
            await _context.SaveChangesAsync();

            decimal partsTotal = model.Parts?
                .Where(x => !string.IsNullOrWhiteSpace(x.PartName) && x.Quantity > 0 && x.UnitPrice >= 0)
                .Sum(x => x.Quantity * x.UnitPrice) ?? 0m;

            decimal chargesTotal = model.Charges?
                .Where(x => !string.IsNullOrWhiteSpace(x.Description) && x.Amount > 0)
                .Sum(x => x.Amount) ?? 0m;

            decimal expensesTotal = model.Expenses?
                .Where(x => !string.IsNullOrWhiteSpace(x.Description) && x.Amount > 0)
                .Sum(x => x.Amount) ?? 0m;

            record.ServiceCost = partsTotal + chargesTotal + expensesTotal;
            record.ServiceType = model.ServiceType;
            record.UpdatedAt = DateTime.Now;

            var completedAirConIds = await _context.ServiceRecordUnits
                .Where(x => x.ServiceRecord.ServiceRequestId == service.ServiceId)
                .Select(x => x.AirConUnitId)
                .Distinct()
                .ToListAsync();

            if (model.Parts != null)
            {
                foreach (var part in model.Parts.Where(p => !string.IsNullOrWhiteSpace(p.PartName) && p.Quantity > 0 && p.UnitPrice >= 0))
                {
                    _context.ServiceParts.Add(new ServicePart
                    {
                        ServiceRecordId = record.Id,
                        AirConUnitId = part.AirConUnitId > 0 ? part.AirConUnitId : null,
                        PartName = part.PartName.Trim(),
                        Qty = part.Quantity,
                        UnitPrice = part.UnitPrice,
                        Total = part.Total
                    });
                }
            }

            if (model.Charges != null)
            {
                foreach (var charge in model.Charges.Where(c => !string.IsNullOrWhiteSpace(c.Description) && c.Amount > 0))
                {
                    _context.ServiceCharges.Add(new ServiceCharge
                    {
                        ServiceRecordId = record.Id,
                        Description = charge.Description.Trim(),
                        Amount = charge.Amount
                    });
                }
            }

            if (model.Expenses != null)
            {
                foreach (var expense in model.Expenses.Where(e => !string.IsNullOrWhiteSpace(e.Description) && e.Amount > 0))
                {
                    _context.ServiceExpenses.Add(new ServiceExpense
                    {
                        ServiceRecordId = record.Id,
                        Description = expense.Description.Trim(),
                        Amount = expense.Amount
                    });
                }
            }

            if (model.Units != null)
            {
                foreach (var unit in model.Units.Where(u => u.ServiceQuantity > 0 && u.AirConUnitIds != null && u.AirConUnitIds.Any()))
                {
                    var remainingIds = unit.AirConUnitIds
                        .Where(x => x > 0 && !completedAirConIds.Contains(x))
                        .Take(unit.ServiceQuantity)
                        .ToList();

                    foreach (var airconId in remainingIds)
                    {
                        var nextDate = DateTime.Now.AddMonths(3);

                        _context.ServiceRecordUnits.Add(new ServiceRecordUnit
                        {
                            ServiceRecordId = record.Id,
                            AirConUnitId = airconId,
                            Accondition = null,
                            ProblemFound = unit.ProblemFound,
                            RepairAction = null,
                            NextServiceDue = nextDate,
                            CreatedAt = DateTime.Now
                        });

                        _context.ServiceReminders.Add(new ServiceReminder
                        {
                            CustomerId = service.CustomerId,
                            AirConUnitId = airconId,
                            ServiceRequestId = service.ServiceId,
                            ReminderDate = nextDate,
                            ReminderType = "Next",
                            SentStatus = false,
                            IsDeleted = false,
                            CreatedAt = DateTime.Now
                        });

                        var aircon = await _context.AirConUnits.FirstOrDefaultAsync(x => x.Id == airconId && x.IsDeleted == false);
                        if (aircon != null) aircon.UpdatedAt = DateTime.Now;
                    }
                }
            }

            await _context.SaveChangesAsync();

            var totalAirConCount = await _context.AirConUnits
                .CountAsync(x => x.CustomerId == service.CustomerId && x.ServiceId == service.ServiceId && x.IsDeleted == false);

            var completedAirConCount = await _context.ServiceRecordUnits
                .Where(x => x.ServiceRecord.ServiceRequestId == service.ServiceId)
                .Select(x => x.AirConUnitId)
                .Distinct()
                .CountAsync();

            bool hasRemaining = completedAirConCount < totalAirConCount;

            service.Status = hasRemaining ? "Remaining" : "Completed";
            service.CompletedAt = hasRemaining ? null : DateTime.Now;
            record.Status = hasRemaining ? "Remaining" : "Completed";

            var technician = await _context.Technicians.FirstOrDefaultAsync(x => x.TechnicianId == techId);
            if (technician != null) technician.IsAvailable = true;

            var appointment = await _context.Appointments.FirstOrDefaultAsync(x => x.AppointmentId == service.AppointmentId);
            if (appointment != null) appointment.Status = service.Status;

            var plans = await _context.TechnicianSchedulePlans
                .Where(x => x.ServiceRequestId == service.ServiceId)
                .ToListAsync();

            foreach (var plan in plans) plan.Status = "Completed";

            await _context.SaveChangesAsync();

            TempData["Success"] = "Service Saved Successfully";

            if (service.Status == "Completed")
                return RedirectToAction("Create", "Payment", new { serviceId = service.ServiceId });

            if (service.Status == "Remaining")
                return RedirectToAction("RemainingOptions", "TechnicianService", new { serviceId = service.ServiceId });

            return RedirectToAction("Details", "ServiceRequest", new { appointmentId = service.AppointmentId });
        }

        private async Task SaveServicePhoto(IFormFile photo, int serviceRecordId, string photoType, string folder)
        {
            if (photo == null || photo.Length == 0) return;

            string extension = Path.GetExtension(photo.FileName);
            string fileName = Guid.NewGuid().ToString() + extension;
            string filePath = Path.Combine(folder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await photo.CopyToAsync(stream);
            }

            var servicePhoto = new ServicePhoto
            {
                ServiceRecordId = serviceRecordId,
                PhotoPath = "/images/service/" + fileName,
                PhotoType = photoType,
                CreatedAt = DateTime.Now,
                IsDeleted = false
            };

            _context.ServicePhotos.Add(servicePhoto);
        }

        [HttpGet]
        public async Task<IActionResult> RemainingOptions(int serviceId)
        {
            var service = await _context.ServiceRequests.FirstOrDefaultAsync(x => x.ServiceId == serviceId);
            if (service == null) return NotFound();

            return View(service);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PreviewInvoiceAsync(CompleteServiceViewModel model)
        {
            var service = await _context.ServiceRequests
                .Include(x => x.Customer)
                .Include(x => x.Technician)
                .FirstOrDefaultAsync(x => x.ServiceId == model.ServiceId);

            if (service == null) return NotFound();
            var groupId = HttpContext.Session.GetInt32("TechnicianGroupId");
            var group = groupId != null
                ? await _context.TechnicianGroups.FirstOrDefaultAsync(g => g.GroupId == groupId.Value)
                : null;

            ViewBag.GroupName = group?.GroupName ?? "—";
            model.CustomerName = service.Customer?.Name;
            model.PhoneNumber = service.Customer?.Phone;
            model.Address = service.Customer?.Address;
            model.TechnicianName = service.Technician?.Name;
            model.JobNo = "JOB-" + service.ServiceId;

            if (model.Units != null)
            {
                foreach (var u in model.Units)
                {
                    if (u.AirConUnitIds == null) u.AirConUnitIds = new List<int>();
                }
            }

            decimal partsTotal = model.Parts?.Sum(x => x.Quantity * x.UnitPrice) ?? 0m;
            decimal chargesTotal = model.Charges?.Sum(x => x.Amount) ?? 0m;
            decimal expensesTotal = model.Expenses?.Sum(x => x.Amount) ?? 0m;
            model.SubTotal = partsTotal + chargesTotal + expensesTotal;
            model.GrandTotal = model.SubTotal;

            model.BeforePhotoPreviews = await ToPreviewList(model.BeforePhotos);
            model.AfterPhotoPreviews = await ToPreviewList(model.AfterPhotos);
            model.ProblemPhotoPreviews = await ToPreviewList(model.ProblemPhotos);

            return View("InvoicePreview", model);
        }

        private async Task<List<string>> ToPreviewList(List<IFormFile>? files)
        {
            var list = new List<string>();
            if (files == null) return list;
            foreach (var f in files)
            {
                if (f == null || f.Length == 0) continue;
                using var ms = new MemoryStream();
                await f.CopyToAsync(ms);
                var base64 = Convert.ToBase64String(ms.ToArray());
                list.Add($"data:{f.ContentType};base64,{base64}");
            }
            return list;
        }

        public async Task<IActionResult> Reminders()
        {
            var technicianId = HttpContext.Session.GetInt32("TechnicianId");
            if (technicianId == null) return RedirectToAction("Login", "Login");

            var reminders = await _context.ServiceReminders
                .AsNoTracking()
                .Include(x => x.Customer)
                .Include(x => x.AirConUnit)
                .Include(x => x.ServiceRequest)
                .Where(x => x.IsDeleted == false && x.SentStatus == false &&
                            x.ServiceRequest != null &&
                            x.ServiceRequest.TechnicianId == technicianId)
                .OrderBy(x => x.ReminderDate)
                .ToListAsync();

            return View(reminders);
        }

        private void CreateServiceReminder(ServiceRequest service, string acCondition)
        {
            int months = acCondition switch
            {
                "Good" => 6,
                "Normal" => 3,
                "Bad" => 1,
                _ => 3
            };

            var reminder = new ServiceReminder
            {
                CustomerId = service.CustomerId,
                ServiceRequestId = service.ServiceId,
                ReminderType = "Next",
                ReminderDate = DateTime.Now.AddMonths(months),
                SentStatus = false,
                CreatedAt = DateTime.Now,
                IsDeleted = false
            };

            _context.ServiceReminders.Add(reminder);
        }

        [HttpPost]
        public async Task<IActionResult> HandleReminder(int id, string action)
        {
            var reminder = await _context.ServiceReminders
                .Include(x => x.AirConUnit)
                .Include(x => x.Customer)
                .Include(x => x.ServiceRequest)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (reminder == null) return NotFound();

            if (action == "Done")
            {
                reminder.SentStatus = true;
                reminder.IsDeleted = true;
            }
            else if (action == "ReAssign")
            {
                reminder.IsDeleted = true;

                var service = new ServiceRequest
                {
                    CustomerId = reminder.CustomerId,
                    Status = "Assigned",
                    CreatedAt = DateTime.Now,
                    ServiceType = "Reminder Service",
                    Location = reminder.Customer?.Address ?? "N/A"
                };

                _context.ServiceRequests.Add(service);

                var schedule = new TechnicianSchedulePlan
                {
                    TechnicianId = (int)reminder.ServiceRequest.TechnicianId,
                    CustomerId = reminder.CustomerId,
                    CustomerName = reminder.Customer?.Name,
                    Title = "Reminder Service",
                    PlanType = "Reminder",
                    PlannedDate = DateTime.Now.AddDays(1),
                    Priority = "High",
                    Status = "Pending",
                    Location = reminder.Customer?.Address ?? "N/A",
                    CreatedAt = DateTime.Now
                };

                _context.TechnicianSchedulePlans.Add(schedule);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction("Dashboard");
        }

        public async Task<IActionResult> MySchedule()
        {
            int techId = HttpContext.Session.GetInt32("TechnicianId") ?? 0;
            if (techId == 0) return RedirectToAction("Login", "Login");

            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);

            var plans = await _context.TechnicianSchedulePlans
                .Include(p => p.Customer)
                .Include(p => p.ServiceRequest)
                .Where(p => p.TechnicianId == techId)
                .OrderBy(p => p.PlannedDate)
                .ToListAsync();

            var vm = new MyScheduleVM
            {
                Plans = plans,
                TodayCount = plans.Count(x => x.PlannedDate >= today && x.PlannedDate < tomorrow),
                UpcomingCount = plans.Count(x => x.PlannedDate >= tomorrow && x.Status != "Completed"),
                HighPriorityCount = plans.Count(x => x.Priority == "High" && x.Status != "Completed"),
                CompletedCount = plans.Count(x => x.Status == "Completed"),
                TodayJobs = plans
                    .Where(x => x.PlannedDate >= today && x.PlannedDate < tomorrow)
                    .OrderBy(x => x.PlannedDate)
                    .ToList()
            };

            return View(vm);
        }

        public async Task<IActionResult> GenerateQR(int customerId)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(x => x.Id == customerId);
            if (customer == null) return Content("Invalid Customer");

            var token = Guid.NewGuid().ToString("N");

            var qr = new CustomerQrToken
            {
                CustomerId = customer.Id,
                Token = token,
                CreatedAt = DateTime.Now,
                ExpiredAt = DateTime.Now.AddDays(7),
                IsUsed = false
            };

            _context.CustomerQrTokens.Add(qr);
            await _context.SaveChangesAsync();

            var url = Url.Action("Verify", "Qr", new { token }, Request.Scheme);

            ViewBag.QrImage = "data:image/png;base64," +
                Convert.ToBase64String(_qrService.GenerateQr(url));

            return View("QrResult");
        }
    }
}