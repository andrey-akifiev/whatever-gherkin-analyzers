Feature: [WE] Act > SignIn

  Scenario: A known user signs in
    Given the user is known
    When the user signs in
    Then the user is signed in
