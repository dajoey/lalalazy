using ECommons.Logging;
using System.Collections.Concurrent;

namespace RotationSolver.Basic.Configuration.RotationConfig;

/// <summary>
/// Base class for rotation configuration.
/// </summary>
internal abstract class RotationConfigBase : IRotationConfig
{
	private readonly PropertyInfo _property;
	private readonly ICustomRotation? _rotation;

	/// <summary>
	/// Gets the name of the configuration.
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// Gets the default value of the configuration.
	/// </summary>
	public string DefaultValue { get; }

	/// <summary>
	/// Gets the display name of the configuration.
	/// </summary>
	public string DisplayName { get; }

	/// <summary>
	/// Gets the combat type of the configuration.
	/// </summary>
	public CombatType Type { get; }

	/// <summary>
	/// </summary>

	/// <summary>
	/// Gets the parent of this configuration.
	/// </summary>
	public string Parent { get; }

	/// <summary>
	/// Gets the parent value of this configuration.
	/// </summary>
	public object? ParentValue { get; private set; }

	/// <summary>
	/// Gets or sets the value of the configuration.
	/// </summary>
	public string Value
	{
		get => Store(false) is { } store && store.TryGetValue(Name, out string? config) ? config : DefaultValue;
		set
		{
			ConcurrentDictionary<string, string>? store = Store(true);
			if (store != null)
			{
				store[Name] = value;
			}

			SetValue(value);
		}
	}

	/// <summary>
	/// The stored option strings this config reads and writes. A PvP rotation's options are stored under the
	/// rotation's own job, so they can be read and edited while another job is played and same-named options
	/// of different jobs stay apart.
	/// </summary>
	/// <param name="create">Whether a missing entry is created (false never creates one).</param>
	private ConcurrentDictionary<string, string>? Store(bool create)
	{
		return _rotation != null
			? Service.Config.RotationSettingsFor(_rotation.Job, create)
			: Service.Config.RotationConfigurations;
	}

	/// <summary>
	/// Gets or sets the collection of rotation configurations.
	/// </summary>
	public IEnumerable<IRotationConfig>? Configs { get; set; }

	/// <summary>
	/// Initializes a new instance of the <see cref="RotationConfigBase"/> class.
	/// </summary>
	/// <param name="rotation">The custom rotation instance.</param>
	/// <param name="property">The property information.</param>
	protected RotationConfigBase(ICustomRotation rotation, PropertyInfo property)
	{
		_property = property ?? throw new ArgumentNullException(nameof(property));
		_rotation = rotation ?? throw new ArgumentNullException(nameof(rotation));

		Name = property.Name;
		DefaultValue = property.GetValue(rotation)?.ToString() ?? string.Empty;
		var attr = property.GetCustomAttribute<RotationConfigAttribute>();
		if (attr != null)
		{
			DisplayName = attr.Name;
			Type = attr.Type;
			Parent = attr.Parent;

			// Use ParentValue from the attribute if specified
			if (attr.ParentValue != null)
			{
				ParentValue = attr.ParentValue;
			}
			// Otherwise, get the actual value from the parent property
			else if (!string.IsNullOrEmpty(Parent))
			{
				PropertyInfo? parentProperty = rotation.GetType().GetProperty(Parent);
				if (parentProperty != null)
				{
					ParentValue = parentProperty.GetValue(rotation);
				}
			}
		}
		else
		{
			DisplayName = Name;
			Type = CombatType.None;
			Parent = string.Empty;
		}

		// Set up initial value
		if (Store(false) is { } stored && stored.TryGetValue(Name, out string? value))
		{
			SetValue(value);
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RotationConfigBase"/> class.
	/// </summary>
	/// <param name="rotation">The custom rotation instance.</param>
	/// <param name="property">The property information.</param>

	/// <summary>
	/// Sets the value of the property.
	/// </summary>
	/// <param name="value">The value to set.</param>
	private void SetValue(string value)
	{
		Type type = _property.PropertyType;
		if (type == null)
		{
			return;
		}

		object? currentRotation = _rotation;
		if (currentRotation == null)
		{
			return; // can't possible update a null rotation
		}

		try
		{
			_property.SetValue(currentRotation, ChangeType(value, type));
		}
		catch (Exception ex)
		{
			// An enum text that names no member is an expected case (a renamed or retired choice kept in an
			// old config): it falls back to the declared default quietly instead of logging an error.
			if (!type.IsEnum || ex is not FormatException)
			{
				PluginLog.Error($"Failed to convert type: {ex.Message}");
			}
			try
			{
				_property.SetValue(currentRotation, ChangeType(DefaultValue, type));
			}
			catch (Exception fallbackEx)
			{
				PluginLog.Error($"Failed to apply default rotation config '{Name}': {fallbackEx.Message}");
			}
		}
	}

	/// <summary>
	/// Changes the type of the value.
	/// </summary>
	/// <param name="value">The value to change.</param>
	/// <param name="type">The target type.</param>
	/// <returns>The converted value.</returns>
	private static object ChangeType(string value, Type type)
	{
		if (type.IsEnum)
		{
			// Attempt to match the value with the enum name
			if (Enum.IsDefined(type, value))
			{
				return Enum.Parse(type, value);
			}

			// Attempt to match the value with the Description attribute
			foreach (FieldInfo field in type.GetFields())
			{
				DescriptionAttribute? descriptionAttribute = field.GetCustomAttribute<DescriptionAttribute>();
				if (descriptionAttribute != null && descriptionAttribute.Description == value)
				{
					return Enum.Parse(type, field.Name);
				}
			}

			// No member matches: the caller falls back to the option's declared default
			// (SetValue), not to the first member of the enum.
			throw new FormatException($"Invalid enum value '{value}' for type '{type.Name}'.");
		}
		else if (type == typeof(bool))
		{
			return bool.Parse(value);
		}
		else if (type == typeof(float))
		{
			return RotationConfigFloat.TryParseValue(value, out var number)
				? number
				: throw new FormatException($"'{value}' is not a valid number.");
		}

		return Convert.ChangeType(value, type) ?? throw new InvalidOperationException($"Failed to convert value '{value}' to type '{type.Name}'.");
	}

	/// <summary>
	/// Executes a command.
	/// </summary>
	/// <param name="set">The rotation config set.</param>
	/// <param name="str">The command string.</param>
	/// <returns><c>true</c> if the command was executed; otherwise, <c>false</c>.</returns>
	public virtual bool DoCommand(IRotationConfigSet set, string str)
	{
		return str.StartsWith(Name);
	}

	/// <summary>
	/// Returns a string that represents the current object.
	/// </summary>
	/// <returns>A string that represents the current object.</returns>
	public override string ToString()
	{
		return Value;
	}
}