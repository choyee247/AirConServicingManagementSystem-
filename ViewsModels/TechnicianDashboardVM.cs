using AirConServicingManagementSystem.Models;

namespace AirConServicingManagementSystem.ViewsModels
{
    public class TechnicianDashboardVM
    {
        public string GroupName { get; set; } = "";
        public string ShopName { get; set; } = "";
        public int TotalMembers { get; set; }
        public int AvailableMembers { get; set; }
        public DateTime CurrentDateTime { get; set; } = DateTime.Now;

        public int AssignedCount { get; set; }
        public int PendingCount { get; set; }
        public int InProgressCount { get; set; }
        public int CompletedCount { get; set; }
        public int TodayJobCount { get; set; }
        public int ReminderCount { get; set; }
        public int ComplaintCount { get; set; }
        public int FeedbackCount { get; set; }
        public double AverageRating { get; set; }

        public List<Technician> Members { get; set; } = new();
        public List<Appointment> RecentAppointments { get; set; } = new();
        public List<TechnicianSchedulePlan> TodayJobs { get; set; } = new();
        public List<ServiceReminder> ServiceReminders { get; set; } = new();
        public List<Complaint> Complaints { get; set; } = new();
        public List<CustomerFeedback> Feedbacks { get; set; } = new();
        public List<ServiceRequest> RecentTasks { get; set; } = new();
    }
}