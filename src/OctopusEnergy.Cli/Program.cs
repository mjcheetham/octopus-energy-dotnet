using Mjcheetham.OctopusEnergy.Cli;

using var app = new CliApplication(Stdio.CreateDefault());
return await app.RunAsync(args);
