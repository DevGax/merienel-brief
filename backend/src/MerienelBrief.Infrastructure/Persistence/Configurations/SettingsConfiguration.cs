using MerienelBrief.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class EditorialSettingConfiguration : IEntityTypeConfiguration<EditorialSetting>
{
    public void Configure(EntityTypeBuilder<EditorialSetting> builder)
    {
        builder.ToTable("editorial_settings", t => t.HasCheckConstraint("ck_editorial_settings_version", "version > 0"));
        builder.HasKey(s => s.Key);
        builder.Property(s => s.Key).HasMaxLength(EditorialSetting.KeyMaxLength);
        builder.Property(s => s.ValueJson).HasColumnName("value").HasColumnType("jsonb").IsRequired();

        // La versión es también el testigo de concurrencia: dos guardados con la misma versión leída no pasan los dos.
        builder.Property(s => s.Version).IsConcurrencyToken();
    }
}
