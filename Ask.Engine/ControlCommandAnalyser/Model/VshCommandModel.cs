using Ask.Core.Services.Extensions;
using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;

namespace Ask.Engine.ControlCommandAnalyser.Model
{
  internal sealed record VshModuleAssignment(int Stand, int Chassis, int Number, SwitchingBusNew Pair, string? LegacyAddress, int PointCount);

  internal sealed record VshModuleIssue(VshModuleAssignment Module, ErrorItem Error, string Message);

  public class VshCommandModel : BaseCommandModel, IHasRackStructure
  {
    /// <inheritdoc />
    public override string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.VSH).DisplayName;

    public Dictionary<BusStructureEnum.Type, List<int?>> BusStructure { get; set; } = new();

    /// <summary>Назначения, рассчитанные по снимку конфигурации в момент трансляции.</summary>
    internal List<VshModuleAssignment> ModuleAssignments { get; } = [];

    /// <summary>Отличает прочитанный снимок модулей (в том числе пустой) от профиля без оборудования.</summary>
    internal bool HasModuleInventory { get; set; }

    /// <summary>Соответствие шасси стойкам по полной конфигурации, включая неиспользуемые рабочим местом модули.</summary>
    internal IReadOnlyDictionary<int, HashSet<int>> ChassisStands { get; set; } =
      new Dictionary<int, HashSet<int>>();

    /// <summary>Диагностики для отображения рядом с назначением модуля, без дублирования ошибок трансляции.</summary>
    internal List<VshModuleIssue> ModuleIssues { get; } = [];

    internal void AddModuleIssue(VshModuleAssignment module, ErrorItem error, string? message = null)
    {
      if (!ModuleIssues.Any(issue => issue.Module == module && issue.Error.Code == error.Code))
        ModuleIssues.Add(new(module, error, message ?? error.Description));
    }

    /// <summary>Границы рабочего места по реальным адресам последней РМ.</summary>
    internal IReadOnlyDictionary<int, int>? WorkplaceStarts { get; set; }
  }
}
