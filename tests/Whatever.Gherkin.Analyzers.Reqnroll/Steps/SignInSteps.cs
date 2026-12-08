namespace Whatever.Gherkin.Analyzers.Reqnroll.Steps;

[Binding]
public class SignInSteps
{
    private bool _known;
    private bool _signedIn;

    [Given("the user is known")]
    public void GivenTheUserIsKnown() => _known = true;

    [When("the user signs in")]
    public void WhenTheUserSignsIn() => _signedIn = _known;

    [Then("the user is signed in")]
    public void ThenTheUserIsSignedIn() => Assert.True(_signedIn);
}
