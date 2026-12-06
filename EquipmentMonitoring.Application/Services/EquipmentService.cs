using EquipmentMonitoring.Application.Abstractions;
using EquipmentMonitoring.Application.DTOs;
using EquipmentMonitoring.Application.Mappings;

namespace EquipmentMonitoring.Application.Services;

public sealed class EquipmentService(IEquipmentRepository repository) : IEquipmentService
{
    public async Task<IReadOnlyList<EquipmentResponseDto>> GetAsync(CancellationToken cancellationToken)
    {
        var equipment = await repository.GetAsync(cancellationToken);
        return equipment.Select(EquipmentMapper.ToResponse).ToArray();
    }
}
