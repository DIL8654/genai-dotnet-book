#!/bin/sh
# Refuse to start with a wrong setting. Then run the program with the arguments given to the container.
set -e
dotnet /app/AgentDesk.dll config-check
exec dotnet /app/AgentDesk.dll "$@"
