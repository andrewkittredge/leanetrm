"""A qualified, enabled provider, priced and enabled model identities and published agents.

They are made through Settings › AI as an administrator would, for the page-assistant checks.

Owned synthetic preview only.
"""

from __future__ import annotations

from typing import TYPE_CHECKING, Any
from uuid import uuid4

from tools.check_agent_administration import RATES
from tools.check_model_qualification import command as provider_command
from tools.check_model_qualification import terms
from tools.check_model_versions import capabilities
from tools.check_model_versions import command as model_command
from tools.check_provider_tests import KEY

if TYPE_CHECKING:
    from tools.check_hosted_assistant import Api
    from tools.preview_client import PreviewClient

AGENTS, MODELS, PROVIDERS = (
    "settings/ai/agents",
    "settings/ai/models",
    "settings/ai/providers",
)


class Fixture:
    """Names everything it makes `Synthetic <label> …` with the run's stamp."""

    def __init__(
        self, admin: Api | PreviewClient, query, manifest, administrator, stamp, label
    ):
        """Stores the admin client, query helper, run stamp, label and USD key SQL.

        Args:
            admin: Administrator client that calls the Settings › AI operations.
            query: Runs SQL on the preview database and returns its text output.
            manifest: Preview manifest naming the reference catalog and revision.
            administrator: User id recorded as the author of inserted rate sets.
            stamp: Run stamp appended to agent names.
            label: Label used in synthetic model display names.
        """
        self.admin, self.query, self.administrator, self.stamp, self.label = (
            admin,
            query,
            administrator,
            stamp,
            label,
        )
        self.usd = f"'{manifest['referenceCatalogId']}','{manifest['referenceRevisionId']}','usd'"

    def provider(self):
        """Returns the `anthropic` provider row from Settings › AI.

        Returns:
            The provider row as listed by the providers operation.
        """
        return next(
            p
            for p in self.admin.call(PROVIDERS)["providers"]
            if p["vendor"] == "anthropic"
        )

    def provider_change(self, action: str):
        """Applies a provider `action` such as `attest` or `enable`.

        Args:
            action: Provider operation path segment, such as `attest` or `enable`.

        Returns:
            The operation's response.
        """
        return self.admin.call(
            f"{PROVIDERS}/{action}",
            provider_command("anthropic", self.provider()["version"]),
        )

    def replace_key(self):
        """A new key leaves the provider unattested and off."""
        self.admin.call(
            f"{PROVIDERS}/key",
            {
                "operationId": str(uuid4()),
                "vendor": "anthropic",
                "expectedVersion": self.provider()["version"],
                "key": KEY,
            },
        )

    def qualify(self):
        """A new key and terms leave the provider unattested and off; attesting and enabling qualify it again."""
        self.replace_key()
        self.admin.call(
            f"{PROVIDERS}/terms", terms("anthropic", self.provider()["version"])
        )
        self.provider_change("attest")
        self.provider_change("enable")

    def row_version(self, model_id):
        """Returns the current row version of model `model_id`.

        Args:
            model_id: Id of the model identity row.

        Returns:
            The row version as an integer.
        """
        return int(
            self.query(f"SELECT version FROM assistant.models WHERE id='{model_id}';")
        )

    def version_of(self, model_id):
        """Returns the latest capability version recorded for `model_id`.

        Args:
            model_id: Id of the model identity.

        Returns:
            The highest recorded capability version.
        """
        return int(
            self.query(
                f"SELECT max(version) FROM assistant.model_versions WHERE model_id='{model_id}';"
            )
        )

    def edit(self, model_id):
        """Records a 4096-token output limit and low/high reasoning efforts.

        Args:
            model_id: Id of the model identity to edit at its current row version.
        """
        self.admin.call(
            f"{MODELS}/edit",
            capabilities(
                model_id,
                self.row_version(model_id),
                outputLimit=4096,
                reasoningEfforts=["low", "high"],
            ),
        )

    def display_name(self, identifier: str):
        """Returns the synthetic display name for a model identifier.

        Args:
            identifier: Model identifier; its last 12 characters enter the name.

        Returns:
            `Synthetic <label> model <suffix>`.
        """
        return f"Synthetic {self.label} model {identifier[-12:]}"

    def model(self, identifier: str, rates: str = RATES):
        """A model identity with recorded capabilities, a rate set in force and switched on.

        Args:
            identifier: Vendor model identifier to add.
            rates: Uncached input, cache read, cache write and output rates as SQL,
                NULL where a dimension is not offered.

        Returns:
            The new model identity's id.
        """
        added = self.admin.call(
            f"{MODELS}/add",
            {
                "operationId": str(uuid4()),
                "vendor": "anthropic",
                "identifier": identifier,
                "displayName": self.display_name(identifier),
            },
        )
        self.edit(added["id"])
        self.query(
            f"INSERT INTO assistant.price_revisions VALUES('{added['id']}',1,'rates',{self.usd},{rates},NULL,NULL,NULL,NULL,NULL,'2020-01-01',NULL,"
            f"'{self.administrator}',clock_timestamp());"
        )
        self.admin.call(
            f"{MODELS}/enable",
            model_command(added["id"], self.row_version(added["id"])),
        )
        return added["id"]

    def create(self, name: str):
        """Creates an agent named `Synthetic <name>` with the run's stamp.

        Args:
            name: Distinguishing part of the agent name.

        Returns:
            The created agent's state.
        """
        return self.admin.call(
            f"{AGENTS}/create",
            {"operationId": str(uuid4()), "name": f"Synthetic {name} {self.stamp}"},
        )

    def save(
        self,
        agent_state: dict[str, Any],
        model_id,
        tools: list[str] | tuple = (
            "read_current_page",
            "read_market_data",
            "read_trades",
        ),
        days: int = 28,
        roles: list[str] | tuple[str, str] = ("trader", "risk_analyst"),
        **limits,
    ):
        """Saves the agent's model, tools, roles, grant days and limits.

        Args:
            agent_state: Agent state supplying the id and expected version.
            model_id: Model identity the agent uses at its latest capability version.
            tools: Tool names the agent may call.
            days: Grant duration in days.
            roles: Roles allowed to use the agent.
            **limits: Overrides for the default run limits.

        Returns:
            The saved agent's state.
        """
        return self.admin.call(
            f"{AGENTS}/save",
            {
                "operationId": str(uuid4()),
                "agentId": agent_state["id"],
                "expectedVersion": agent_state["version"],
                "description": "Answers questions about the page it is opened on.",
                "instructions": "Synthetic agent instructions.",
                "modelId": model_id,
                "modelVersion": self.version_of(model_id),
                "reasoning": "low",
                "caching": False,
                "tools": list(tools),
                "allowedRoles": list(roles),
                "limits": {
                    "toolSteps": 8,
                    "inputTokens": 200000,
                    "outputTokens": 2048,
                    "elapsedSeconds": 120,
                    "readSeconds": 15,
                    "retries": 2,
                    "historyTurns": 20,
                    **limits,
                },
                "grantDays": days,
            },
        )

    def publish(self, agent_state: dict[str, Any]):
        """Publishes the agent at its expected version.

        Args:
            agent_state: Agent state supplying the id and expected version.

        Returns:
            The published agent's state.
        """
        return self.admin.call(
            f"{AGENTS}/publish",
            {
                "operationId": str(uuid4()),
                "agentId": agent_state["id"],
                "expectedVersion": agent_state["version"],
            },
        )
