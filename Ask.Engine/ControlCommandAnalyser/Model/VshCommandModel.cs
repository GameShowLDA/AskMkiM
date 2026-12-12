using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;

namespace Ask.Engine.ControlCommandAnalyser.Model
{
  public class VshCommandModel : BaseCommandModel, IHasRackStructure
  {
    /// <inheritdoc />
    public override string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.VSH).DisplayName;

    public Dictionary<BusStructureEnum.Type, List<int?>> BusStructure { get; set; } = new();

    /// <summary>
    /// Номера блоков, подключенных к каждой стойке коммутации.
    /// Номер стойки задается индексом пары шин А/В (А1,В1; А2,В2 и т. д.).
    /// </summary>
    public Dictionary<int, List<int>> RackBlockConnections { get; set; } = new();

    /// <summary>
    /// Цепи соединения блоков, указанные в конце команды между разделителями '*'.
    /// </summary>
    public List<List<int>> BlockConnectionSchemes { get; set; } = new();
  }
}
