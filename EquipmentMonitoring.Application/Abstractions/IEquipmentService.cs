using EquipmentMonitoring.Application.DTOs;

namespace EquipmentMonitoring.Application.Abstractions;

public interface IEquipmentService
{
    Task<IReadOnlyList<EquipmentResponseDto>> GetAsync(CancellationToken cancellationToken);
}
