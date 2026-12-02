using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace AirConServicingManagementSystem.Models;

public partial class AirConUnit
{
    [Key]
    public int Id { get; set; }

    public int CustomerId { get; set; }

    public int BrandId { get; set; }

    public int ModelId { get; set; }

    [StringLength(100)]
    public string? SerialNumber { get; set; }

    [Column("CapacityHP")]
    [StringLength(20)]
    public string? CapacityHp { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? InstallationDate { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CreatedAt { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? UpdatedAt { get; set; }

    public bool? IsDeleted { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? DeletedAt { get; set; }

    public int? WarrantyPeriodMonths { get; set; }

    [StringLength(50)]
    public string? AirConType { get; set; }

    public int? NextServiceOption { get; set; }

    [StringLength(50)]
    public string? InstallationType { get; set; }

    public int? ServiceId { get; set; }

    public int? ShopId { get; set; }

    [ForeignKey("BrandId")]
    [InverseProperty("AirConUnits")]
    public virtual AirConBrand Brand { get; set; } = null!;

    [ForeignKey("CustomerId")]
    [InverseProperty("AirConUnits")]
    public virtual Customer Customer { get; set; } = null!;

    [InverseProperty("AirCon")]
    public virtual ICollection<MaintenanceSchedule> MaintenanceSchedules { get; set; } = new List<MaintenanceSchedule>();

    [ForeignKey("ModelId")]
    [InverseProperty("AirConUnits")]
    public virtual AirConModel Model { get; set; } = null!;

    [ForeignKey("ServiceId")]
    [InverseProperty("AirConUnits")]
    public virtual ServiceRequest? Service { get; set; }

    [InverseProperty("AirConUnit")]
    public virtual ICollection<ServicePart> ServiceParts { get; set; } = new List<ServicePart>();

    [InverseProperty("AirConUnit")]
    public virtual ICollection<ServicePhoto> ServicePhotos { get; set; } = new List<ServicePhoto>();

    [InverseProperty("AirConUnit")]
    public virtual ICollection<ServiceRecordUnit> ServiceRecordUnits { get; set; } = new List<ServiceRecordUnit>();

    [InverseProperty("AirConUnit")]
    public virtual ICollection<ServiceReminder> ServiceReminders { get; set; } = new List<ServiceReminder>();

    [InverseProperty("AirCon")]
    public virtual Warranty? Warranty { get; set; }
}
