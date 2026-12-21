using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Is2l.Host;

public interface IHostVerbs
{
	IReadOnlyList<string> Words { get; }

	bool Register(IHostVerb verb);

	bool Unregister(IHostVerb verb);
}

public interface IHostVerb
{
	string Op { get; }

	string? Sub => null;

	string Owner { get; }

	string Help { get; }

	Task<IReadOnlyDictionary<string, object?>> HandleAsync(IHostVerbCall call);
}

public interface IHostVerbCall
{
	string Op { get; }

	string? Sub { get; }

	JsonElement Root { get; }

	CancellationToken Cancellation { get; }
}
